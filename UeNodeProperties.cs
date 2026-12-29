using System.Buffers.Binary;
using System.Globalization;

namespace NexusStudio;

// Read the UObject prefix of one versioned UEdGraphNode export. The pin array
// follows Super::Serialize, including the optional UObject GUID (not NodeGuid).
internal sealed record UeNodeProperties(int PinsOffset, string Member, int X, int Y, bool Disabled)
{
    internal int Owner { get; init; }
    internal bool SelfContext { get; init; }
    internal int Target { get; init; }

    internal static UeNodeProperties Read(byte[] data, string[] names, int version) =>
        new Reader(data, names, version).Read();

    private sealed class Reader(byte[] data, string[] names, int version)
    {
        const int TagExtensions = 1011, CompleteType = 1012;
        int pos, remainingTags = 4096;

        static void Require(bool valid)
        {
            if (!valid) throw new InvalidDataException("蓝图节点属性损坏或序列化格式不支持。");
        }

        int Take(int length, int end)
        {
            Require(length >= 0 && length <= end - pos);
            int start = pos;
            pos += length;
            return start;
        }

        int Int(int end) => BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(Take(4, end), 4));
        byte Byte(int end) => data[Take(1, end)];

        string Name(int end)
        {
            int index = Int(end), number = Int(end);
            Require((uint)index < (uint)names.Length && number >= 0);
            string name = names[index];
            Require(name is { Length: > 0 and <= 1024 });
            return number == 0 ? name : name + "_" + (number - 1).ToString(CultureInfo.InvariantCulture);
        }

        void Extensions(int end)
        {
            int flags = Byte(end);
            Require((flags & ~6) == 0);
            if ((flags & 2) != 0) Require(Byte(end) <= 6 && Int(end) is 0 or 1);
            if ((flags & 4) != 0) Require(Int(end) is 0 or 1);
        }

        // FPropertyTag (PropertyTag.cpp). Keep each payload inside the containing
        // struct and skip unrelated values by their declared byte count.
        readonly record struct Tag(string Name, string Type, string Inner, int End, int Flags);

        Tag? Next(int end)
        {
            Require(--remainingTags >= 0);
            string name = Name(end);
            if (name == "None") return null;
            string type = Name(end), inner = "";
            int size, flags = 0;
            if (version >= CompleteType)
            {
                // FPropertyTypeName is a pre-order tree of (FName, inner count).
                int pending = Int(end);
                for (int i = 1; pending != 0; i++)
                {
                    Require(i < 64 && pending is > 0 and <= 64);
                    string parameter = Name(end);
                    if (i == 1) inner = parameter;
                    int count = Int(end);
                    Require(count is >= 0 and <= 64);
                    pending += count - 1;
                }
                size = Int(end);
                flags = Byte(end);
                Require((flags & ~0x3f) == 0);
                if ((flags & 1) != 0) Require(Int(end) >= 0);
                if ((flags & 2) != 0) Take(16, end);
                if ((flags & 4) != 0) Extensions(end);
            }
            else
            {
                // UE4 editor exports (version 0 here) and early UE5 use
                // LoadPropertyTagNoFullType, including a one-byte GUID flag.
                size = Int(end);
                Require(Int(end) >= 0);
                switch (type)
                {
                    case "StructProperty": inner = Name(end); Take(16, end); break;
                    case "BoolProperty": flags = Byte(end) << 4; Require(flags <= 16); break;
                    case "MapProperty": Name(end); Name(end); break;
                    case "ArrayProperty" or "OptionalProperty" or "SetProperty" or "ByteProperty" or "EnumProperty":
                        inner = Name(end); break;
                }
                int guid = Byte(end);
                Require(guid <= 1);
                if (guid != 0) Take(16, end);
                if (version >= TagExtensions) Extensions(end);
            }
            Require(size >= 0 && size <= end - pos);
            return new Tag(name, type, inner, pos + size, flags);
        }

        string ReadName(Tag tag)
        {
            Require(tag.End - pos == 8);
            string value = Name(tag.End);
            return value == "None" ? "" : value;
        }

        int owner, target;
        bool selfContext;

        string Reference(int end, string type)
        {
            string member = "";
            while (Next(end) is Tag tag)
            {
                if ((tag.Flags & 0x20) == 0)
                {
                    switch (type, tag.Name, tag.Type)
                    {
                        case ("Key", "KeyName", "NameProperty"):
                        case ("MemberReference", "MemberName", "NameProperty"): member = ReadName(tag); break;
                        case ("MemberReference", "MemberParent", "ObjectProperty"): owner = Int(tag.End); break;
                        case ("MemberReference", "bSelfContext", "BoolProperty"): selfContext = (tag.Flags & 16) != 0; break;
                        case ("GraphReference", "MacroGraph", "ObjectProperty"): target = Int(tag.End); break;
                        case ("GraphReference", "GraphBlueprint", "ObjectProperty"): owner = Int(tag.End); break;
                    }
                }
                pos = tag.End;
            }
            Require(pos == end);
            return member;
        }

        public UeNodeProperties Read()
        {
            Require(version == 0 || version is >= 1000 and <= 1018);
            int end = data.Length;
            if (version >= TagExtensions)
            {
                // UStruct::SerializeTaggedProperties writes this only for a UClass.
                int control = Byte(end);
                Require(control == 0 || (control == 2 && Byte(end) <= 6));
            }
            int x = 0, y = 0;
            string member = "", custom = "", component = "", callback = "";
            string enabled = "ENodeEnabledState::Enabled";
            bool legacyEnabled = true, userSet = false;
            while (Next(end) is Tag tag)
            {
                if ((tag.Flags & 0x20) == 0)
                {
                    switch (tag.Type, tag.Name)
                    {
                        case ("IntProperty", "NodePosX"): x = Int(tag.End); break;
                        case ("IntProperty", "NodePosY"): y = Int(tag.End); break;
                        case ("NameProperty", "CustomFunctionName"): custom = ReadName(tag); break;
                        case ("NameProperty", "DelegatePropertyName"): callback = ReadName(tag); break;
                        case ("NameProperty", "ComponentPropertyName"): component = ReadName(tag); break;
                        case ("NameProperty", "TimelineName" or "InputActionName" or "InputAxisName"): member = ReadName(tag); break;
                        case ("ObjectProperty", "InputAction" or "BoundGraph"): target = Int(tag.End); break;
                        case ("StructProperty", "InputKey") when tag.Inner == "Key" && (tag.Flags & 8) == 0:
                        case ("StructProperty", "MacroGraphReference") when tag.Inner == "GraphReference" && (tag.Flags & 8) == 0:
                        case ("StructProperty", "FunctionReference" or "EventReference" or "VariableReference" or "DelegateReference")
                            when tag.Inner == "MemberReference" && (tag.Flags & 8) == 0:
                            member = Reference(tag.End, tag.Inner);
                            break;
                        case ("EnumProperty", "EnabledState") when tag.Inner == "ENodeEnabledState":
                            enabled = ReadName(tag);
                            break;
                        case ("BoolProperty", "bIsNodeEnabled" or "bIsNodeEnabled_DEPRECATED"):
                            legacyEnabled = (tag.Flags & 16) != 0;
                            break;
                        case ("BoolProperty", "bUserSetEnabledState"): userSet = (tag.Flags & 16) != 0; break;
                    }
                }
                pos = tag.End;
            }
            int guid = Int(end);
            Require(guid is 0 or 1);
            if (guid == 1) Take(16, end);
            Require(end - pos >= 4); // Leave the pin count for the pin reader.
            if (custom.Length != 0) member = custom;
            if (component.Length != 0 && callback.Length != 0) member = component + "." + callback;
            bool disabled = enabled == "ENodeEnabledState::Disabled"
                || (!legacyEnabled && !userSet && enabled == "ENodeEnabledState::Enabled");
            return new(pos, member, x, y, disabled) { Owner = owner, Target = target, SelfContext = selfContext };
        }
    }
}
