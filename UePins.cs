using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace NexusStudio;

internal sealed record UePin(Guid Id,string Name,bool Output,string Category,(int Node,Guid Pin)[] Links) {
    public string DefaultValue {get;init;}="";
}

// Mirrors the editor-only native serialization in EdGraphPin.cpp. Offset is the
// start of the owning-node pin array, immediately after UObject serialization.
internal static class UePins {
    static readonly Guid Blueprints=new("B0D832E41F894F0DACCF7EB736FD4AA2");
    static readonly Guid Framework=new("CFFC743F43B04480939114DF171D2073");
    static readonly Guid Editor=new("E4B068EDF49442E9A231DA0B2E46BB41");
    static readonly Guid Release=new("9C54D522A8264FBE9421074661B482D0");
    static readonly Guid Main5=new("697DD581E64F41ABAA4A51ECBEB7B628");
    static readonly Guid Release5=new("D89B5E4224BD4D468412ACA8DF641779");
    static readonly Guid Fortnite=new("601D1886AC644F84AA16D3DE0DEAC7D6");

    internal static UePin[] Read(byte[] data,int offset,string[] names,int version,int nodeIndex,
        IReadOnlyDictionary<Guid,int> customVersions) {
        int Ver(Guid key)=>customVersions.GetValueOrDefault(key,-1);
        if((version!=0&&version is <1000 or >1018)||Ver(Blueprints)<4||Ver(Framework)<31||Ver(Editor)<32)
            throw new InvalidDataException("不支持此版本的蓝图引脚序列化格式");
        Require(data.Length<=4*1024*1024&&(uint)offset<=(uint)data.Length&&nodeIndex>0);
        return new Reader(data,offset,names,Ver(Main5)>=50,Ver(Release)>=32,
            Ver(Release5)>=36,Ver(Fortnite)>=260).Pins(nodeIndex);
    }

    static void Require(bool valid) {
        if(!valid)throw new InvalidDataException("蓝图引脚数据损坏或超出读取上限");
    }

    // Never expose arbitrary default strings, object paths or localized text.
    static string Scalar(string category,string value) {
        if(value.Length==0||value.Any(c=>!char.IsAscii(c)||char.IsWhiteSpace(c)||char.IsControl(c)))return "";
        var culture=CultureInfo.InvariantCulture;
        bool valid=category.ToLowerInvariant() switch {
            "bool"=>bool.TryParse(value,out _),
            "byte"=>byte.TryParse(value,NumberStyles.None,culture,out _),
            "int"=>int.TryParse(value,NumberStyles.AllowLeadingSign,culture,out _),
            "int64"=>long.TryParse(value,NumberStyles.AllowLeadingSign,culture,out _),
            "float" or "double" or "real"=>double.TryParse(value,NumberStyles.Float,culture,out var n)&&double.IsFinite(n),
            _=>false
        };
        return valid?value:"";
    }

    sealed class Reader(byte[] data,int offset,string[] names,bool sourceIndex,bool wrapper,bool singlePrecision,bool devNotes) {
        int cursor=offset,remainingRefs=65536,remainingTexts=32768;

        ReadOnlySpan<byte> Take(int size) {
            Require((uint)size<=(uint)(data.Length-cursor));
            var bytes=data.AsSpan(cursor,size);
            cursor+=size;
            return bytes;
        }
        int Int()=>BinaryPrimitives.ReadInt32LittleEndian(Take(4));
        int Count(int max) {
            int value=Int();
            Require((uint)value<=(uint)max);
            return value;
        }
        bool Flag()=>Count(1)!=0; // FArchive serializes bool as uint32
        Guid PinId() {
            // FGuid consists of four little-endian uint32s. Preserve UE's hex ordering.
            Span<byte> bytes=stackalloc byte[16];
            for(int i=0;i<16;i+=4)BinaryPrimitives.WriteInt32BigEndian(bytes[i..],Int());
            var id=new Guid(bytes,bigEndian:true);
            Require(id!=Guid.Empty);
            return id;
        }
        string Name() {
            int index=Int(),number=Count(int.MaxValue);
            Require((uint)index<(uint)names.Length&&names[index] is {Length:<=1024});
            return number==0?names[index]:names[index]+"_"+(number-1).ToString(CultureInfo.InvariantCulture);
        }
        string StringField(bool keep=false) {
            int count=Int();
            if(count==0)return "";
            Require(count is >=-1048576 and <=1048576);
            int width=count<0?2:1;
            var bytes=Take(Math.Abs(count)*width);
            Require(bytes[^1]==0&&(width==1||bytes[^2]==0));
            if(!keep||Math.Abs(count)>49)return "";
            return (width==1?Encoding.Latin1:Encoding.Unicode).GetString(bytes[..^width]);
        }

        // FText::SerializeText / TextHistory.cpp. Unsupported histories abort
        // this node rather than seeking ahead for something that looks like a pin.
        void Text(int depth=0) {
            Require(depth<=8&&--remainingTexts>=0);
            Take(4); // flags
            byte history=Take(1)[0];
            switch(history){
                case 255: // None (including culture-invariant strings)
                    if(Flag())StringField();
                    break;
                case 0: // Base: namespace, key, source, optional developer notes
                    StringField();StringField();StringField();
                    if(devNotes)StringField();
                    break;
                case 1: // NamedFormat
                case 2: // OrderedFormat
                    Text(depth+1);
                    for(int n=Count(256);n>0;n--){
                        if(history==1)StringField();
                        switch(Take(1)[0]){
                            case 0:case 1:case 3:case 5:Take(8);break;
                            case 2:Take(4);break;
                            case 4:Text(depth+1);break;
                            default:throw new InvalidDataException("不支持此引脚文本参数类型");
                        }
                    }
                    break;
                case 10:Text(depth+1);Take(1);break; // Transform
                case 11:Name();StringField();break; // StringTableEntry
                default:throw new InvalidDataException("不支持此引脚文本格式");
            }
        }

        (int Node,Guid Pin)? Reference() {
            Require(--remainingRefs>=0);
            if(Flag())return null; // bNullPtr
            return (Int(),PinId()); // signed FPackageIndex, then FGuid
        }
        string PinType(out bool container) {
            string category=Name();
            Name();Take(4); // subcategory and object index
            int kind=Take(1)[0];
            Require(kind<=3);
            container=kind!=0;
            if(kind==3){ // Map: FEdGraphTerminalType
                Name();Name();Take(4);
                Flag();Flag();
                if(wrapper)Flag();
            }
            Flag();Flag(); // reference, weak
            Take(4);Name();Take(16); // FSimpleMemberReference
            Flag(); // const
            if(wrapper)Flag();
            if(singlePrecision)Flag();
            return category;
        }
        internal UePin[] Pins(int owner) {
            var pins=new List<UePin>();
            for(int n=Count(4096);n>0;n--){
                if(Reference() is not { } pin)continue;
                // SerializePin writes the reference before the native pin body,
                // which repeats both fields. Both must match the current export.
                Require(pin.Node==owner&&Int()==owner&&PinId()==pin.Pin);
                string name=Name();
                Text(); // PinFriendlyName
                if(sourceIndex)Take(4);
                StringField(); // tooltip
                byte direction=Take(1)[0];
                Require(direction<=1);
                string category=PinType(out bool container);
                string value=StringField(direction==0&&!container);
                StringField();Take(4);Text(); // autogenerated default, object, text
                var links=new List<(int Node,Guid Pin)>();
                for(int k=Count(remainingRefs);k>0;k--)
                    if(Reference() is { } target)links.Add(target);
                for(int k=Count(remainingRefs);k>0;k--)Reference(); // subpins
                Reference();Reference(); // parent and pass-through are not wires
                Take(16); // PersistentGuid
                int flags=Count(255);
                pins.Add(new(pin.Pin,name,direction==1,category,[..links]){
                    DefaultValue=links.Count==0&&(flags&8)==0?Scalar(category,value):""
                });
            }
            // Derived K2 classes may serialize extra data after the native array.
            return [..pins];
        }
    }
}
