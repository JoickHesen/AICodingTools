using System.Text;

namespace NexusStudio;

internal sealed record UeExport(int Index, string Name, string ClassName, int Outer, long Offset, int Size)
{
    internal int ScriptEnd { get; init; }
}

internal sealed record UeExports(string[] Names, UeExport[] Objects, int Version)
{
    internal Dictionary<Guid, int> CustomVersions { get; init; } = [];
    internal string[] Imports { get; init; } = [];

    internal string ObjectName(int index) => index switch
    {
        < 0 when index >= -Imports.Length => Imports[-index - 1],
        > 0 when index <= Objects.Length => Objects[index - 1].Name,
        _ => ""
    };

    internal static UeExports Read(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        using var reader = new BinaryReader(file);
        return new UePackage.Header(reader).ReadExports();
    }
}

// UE4/UE5 loose editor packages. Only the summary and selected tables in TotalHeaderSize
// are read. Never deserialize exports, run UE, or infer links from arbitrary strings.
internal sealed record UePackage(string ClassName, string ParentClass, string NativeParentClass,
    string[] Imports, string[] SoftReferences)
{
    internal string ClassPath { get; init; } = "";

    internal static UePackage Read(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        using var reader = new BinaryReader(file);
        return new Header(reader).Read(Path.GetFileNameWithoutExtension(path));
    }

    private readonly record struct Table(int Count, int Offset);
    private readonly record struct Summary(int Ue4, int Version, int Flags, int HeaderSize, long BulkStart,
        string Package, Table Imports, Table Exports, Table Soft, int Registry);

    internal sealed class Header(BinaryReader input)
    {
        // ObjectVersion.h, EUnrealEngineObjectUE4Version and UE5Version through UE 5.8.
        const int NameHashes = 504, PreloadDependencies = 507, SearchableNames = 510,
            SoftObjectPath = 514, LocalizationId = 516, PackageOwner = 518,
            NonOuterPackageImport = 520, AssetRegistryDependencyFlags = 521;
        const int OptionalResources = 1003, SoftObjectPaths = 1008, ScriptOffsets = 1010, Metadata = 1014,
            VerseCells = 1015, SavedHash = 1016, ImportHierarchies = 1018;
        const int MaxHeader = 64 * 1024 * 1024;
        const int MaxEntries = 131072;
        const int MaxName = 1024;
        readonly Stream file = input.BaseStream;
        readonly List<int> offsets = [];
        long limit = Math.Min(input.BaseStream.Length, MaxHeader);
        int textBudget = 8 * 1024 * 1024;
        string[] names = [];

        static void Require(bool valid)
        {
            if (!valid) throw new InvalidDataException("UE 资产包格式不支持、头部损坏或超过读取上限。");
        }

        void Check(long bytes) => Require(bytes >= 0 && bytes <= limit - file.Position);

        void Skip(int bytes)
        {
            Check(bytes);
            file.Position += bytes;
        }

        int Int()
        {
            Check(4);
            return input.ReadInt32();
        }

        long Long()
        {
            Check(8);
            return input.ReadInt64();
        }

        int Count(int max)
        {
            int value = Int();
            Require(value >= 0 && value <= max);
            return value;
        }

        // A negative FString count is a UTF-16LE code-unit count, including the terminator.
        string Text(bool keep = true)
        {
            int length = Int();
            if (length == 0) return "";
            bool wide = length < 0;
            long units = Math.Abs((long)length);
            Check(units * (wide ? 2 : 1));
            if (!keep)
            {
                Skip((int)units * (wide ? 2 : 1));
                return "";
            }
            Require(units <= MaxName && units <= textBudget);
            textBudget -= (int)units;
            int size = (int)units * (wide ? 2 : 1);
            Span<byte> bytes = stackalloc byte[size];
            file.ReadExactly(bytes);
            Require(bytes[^1] == 0 && (!wide || bytes[^2] == 0));
            var text = wide ? Encoding.Unicode.GetString(bytes[..^2]) : Encoding.Latin1.GetString(bytes[..^1]);
            Require(!text.Contains('\0'));
            return text;
        }

        string Name(bool keep = true)
        {
            int index = Count(names.Length - 1);
            int number = Count(int.MaxValue);
            if (!keep) return "";
            string name = names[index];
            if (number == 0 || name == "None") return name;
            Require(textBudget >= name.Length + 11);
            textBudget -= name.Length + 11;
            return name + "_" + (number - 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        int Offset()
        {
            int pos = Int();
            if (pos > 0) offsets.Add(pos);
            return pos;
        }

        Table ReadTable(int max = MaxEntries)
        {
            var table = new Table(Count(max), Offset());
            Require(table.Count == 0 || table.Offset > 0);
            return table;
        }

        // Each table is bounded by the next declared section, even for corrupt lengths.
        void Start(int pos)
        {
            limit = offsets.Where(x => x > pos).Min();
            file.Position = pos;
        }

        Summary ReadHeader(Dictionary<Guid, int>? customVersions = null)
        {
            // CoreUObject/Private/UObject/PackageFileSummary.cpp, little-endian, versioned.
            Require((uint)Int() == 0x9E2A83C1);
            int legacy = Int();
            Require(legacy is -7 or -8 or -9);
            Skip(4); // LegacyUE3Version
            int ue4 = Int();
            int version = legacy == -7 ? 0 : Int();
            Require(legacy == -7 ? ue4 is >= NameHashes and <= 522
                : ue4 == 522 && version is >= 1000 and <= ImportHierarchies);
            Require(Int() == 0); // FileVersionLicenseeUE
            if (version >= SavedHash)
            {
                Skip(20);
                limit = Count((int)limit);
            }
            int customCount = Count(4096);
            if (customVersions == null) Skip(customCount * 20);
            else
            {
                for (int i = 0; i < customCount; i++)
                {
                    // FGuid stores four little-endian uint32s. Its canonical text
                    // prints A, B, C, D in order, unlike System.Guid(byte[]).
                    Guid key = Guid.ParseExact($"{Int():X8}{Int():X8}{Int():X8}{Int():X8}", "N");
                    Require(customVersions.TryAdd(key, Int()));
                }
            }
            if (version < SavedHash) limit = Count((int)limit);
            int header = (int)limit;
            string package = Text(); // older packages store FolderName here, often "None"
            int flags = Int();
            Require((flags & 0x80000200u) == 0); // PKG_FilterEditorOnly | PKG_Cooked
            Table nameMap = ReadTable();
            if (version >= SoftObjectPaths) ReadTable(int.MaxValue);
            if (ue4 >= LocalizationId) Text(false);
            ReadTable(int.MaxValue); // gatherable text
            Table exports = ReadTable(int.MaxValue);
            Table imports = ReadTable();
            if (version >= VerseCells)
            {
                ReadTable(int.MaxValue);
                ReadTable(int.MaxValue);
            }
            if (version >= Metadata) Offset();
            Offset(); // DependsOffset
            Table soft = ReadTable();
            if (ue4 >= SearchableNames) Offset();
            Offset(); // ThumbnailTableOffset
            if (version >= ImportHierarchies) ReadTable(int.MaxValue);
            if (version < SavedHash) Skip(16); // LegacyGuid
            if (ue4 >= PackageOwner)
            {
                Skip(16); // PersistentGuid
                if (ue4 < NonOuterPackageImport) Skip(16); // OwnerPersistentGuid
            }
            Skip(Count(4096) * 8); // generations
            for (int i = 0; i < 2; i++)
            {
                Skip(10); // saved and compatible FEngineVersion
                Text(false);
            }
            Require(Int() == 0 && Int() == 0); // no package-level compression
            Skip(4); // PackageSource
            int additional = Count(4096);
            for (int i = 0; i < additional; i++) Text(false);
            int registry = Offset();
            long bulkStart = Long();
            Skip(4); // WorldTileInfoDataOffset
            Skip(Count(65536) * 4); // ChunkIDs
            if (ue4 >= PreloadDependencies) Skip(8);
            if (version >= 1001) Skip(4); // NamesReferencedFromExportDataCount
            if (version >= 1002) Skip(8); // PayloadTocOffset
            if (version >= 1009) Skip(4); // DataResourceOffset
            Require(nameMap.Count > 0 && registry >= 0);
            Require(offsets.All(x => x >= file.Position && x <= header));
            offsets.Add(header);
            Require(nameMap.Offset < header && (imports.Count == 0 || imports.Offset < header)
                && (soft.Count == 0 || soft.Offset < header) && registry < header);

            Start(nameMap.Offset);
            Check(nameMap.Count * 8);
            names = new string[nameMap.Count];
            for (int i = 0; i < names.Length; i++)
            {
                names[i] = Text();
                Skip(4); // non-case-preserving and case-preserving hashes
            }

            return new(ue4, version, flags, header, bulkStart, package, imports, exports, soft, registry);
        }

        void ReadImports(Summary summary, HashSet<string>? hardRefs, string[]? objects)
        {
            var imports = summary.Imports;
            int ue4 = summary.Ue4, version = summary.Version;
            if (imports.Count > 0)
            {
                Start(imports.Offset);
                int stride = version >= OptionalResources ? 40 : ue4 >= NonOuterPackageImport ? 36 : 28;
                Check(imports.Count * stride);
                for (int i = 0; i < imports.Count; i++)
                {
                    // FObjectImport. Every outer import is itself in this table, so
                    // collecting its top-level package once also covers nested objects.
                    Name(false); // ClassPackage
                    Name(false); // ClassName
                    int outer = Int();
                    Require(outer >= -imports.Count && outer <= summary.Exports.Count);
                    string obj = Name(outer == 0 || objects != null);
                    string owner = ue4 >= NonOuterPackageImport ? Name(hardRefs != null) : "None";
                    if (version >= OptionalResources) Require(Int() is 0 or 1);
                    if (objects != null) objects[i] = obj;
                    string dependency = owner == "None" ? obj : owner;
                    if (hardRefs != null && IsPackage(dependency)) hardRefs.Add(dependency);
                }
            }
        }

        public UePackage Read(string assetName)
        {
            var summary = ReadHeader();
            var soft = summary.Soft;
            int ue4 = summary.Ue4, registry = summary.Registry;
            string package = IsPackage(summary.Package) ? summary.Package : assetName;
            var hardRefs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var softRefs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            ReadImports(summary, hardRefs, null);
            if (soft.Count > 0)
            {
                Start(soft.Offset);
                Check(soft.Count * (ue4 >= SoftObjectPath ? 8 : 4));
                for (int i = 0; i < soft.Count; i++)
                {
                    string dependency = ue4 >= SoftObjectPath ? Name() : Text();
                    if (IsPackage(dependency)) softRefs.Add(dependency);
                }
            }
            hardRefs.Remove(package);
            softRefs.Remove(package);
            var (type, parent, native) = registry == 0 ? ("", "", "")
                : ReadRegistry(registry, package, ue4 >= AssetRegistryDependencyFlags);
            return new(type[(type.LastIndexOf('.') + 1)..], parent, native, [.. hardRefs], [.. softRefs])
            {
                ClassPath = NormalizeClassPath(type)
            };
        }

        // FObjectExport in ObjectResource.cpp. This second pass is only requested
        // for an individual Blueprint. The project scan never builds export arrays.
        public UeExports ReadExports()
        {
            var customVersions = new Dictionary<Guid, int>();
            var summary = ReadHeader(customVersions);
            Table exports = summary.Exports;
            int version = summary.Version;
            Require(summary.Ue4 >= 511 && (summary.Flags & 0x2000) == 0); // 64-bit offsets, tagged properties
            Require(exports.Count is > 0 and <= MaxEntries && exports.Offset < summary.HeaderSize);
            var imports = new string[summary.Imports.Count];
            ReadImports(summary, null, imports);
            Start(exports.Offset);
            // Base record is 88 bytes. PackageGuid was removed at 1005 and its
            // replacement bIsInheritedInstance was introduced one version later.
            int stride = 88 + (version < 1005 ? 16 : 0) + (version >= 1006 ? 4 : 0)
                + (version >= OptionalResources ? 4 : 0) + (version >= ScriptOffsets ? 16 : 0);
            Require(limit - file.Position == exports.Count * stride);
            long end = file.Length;
            if (summary.BulkStart > 0)
            {
                Require(summary.BulkStart >= summary.HeaderSize && summary.BulkStart <= end);
                end = summary.BulkStart;
            }

            int Index()
            {
                int value = Int();
                Require(value >= -imports.Length && value <= exports.Count);
                return value;
            }
            var rows = new (string Name, int Class, int Outer, long Offset, int Size, int ScriptEnd)[exports.Count];
            for (int i = 0; i < rows.Length; i++)
            {
                int cls = Index();
                Index(); // SuperIndex
                Index(); // TemplateIndex
                int outer = Index();
                Require(outer != i + 1 && cls != i + 1);
                string name = Name();
                Skip(4); // ObjectFlags
                long size = Long(), offset = Long();
                Require(size is >= 0 and <= int.MaxValue && offset >= summary.HeaderSize && offset <= end - size);
                Skip(stride - 44 - (version >= ScriptOffsets ? 16 : 0));
                int scriptEnd = 0;
                if (version >= ScriptOffsets)
                {
                    long first = Long(), last = Long();
                    Require(first >= 0 && first <= last && last <= size);
                    scriptEnd = (int)last;
                }
                rows[i] = (name, cls, outer, offset, (int)size, scriptEnd);
            }

            // FPackageIndex uses one-based local export indices, negative import
            // indices, and zero for UClass. A class may be a later export.
            var result = new UeExport[rows.Length];
            for (int i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                string cls = row.Class < 0 ? imports[-row.Class - 1]
                    : row.Class > 0 ? rows[row.Class - 1].Name : "Class";
                result[i] = new(i + 1, row.Name, cls, row.Outer, row.Offset, row.Size) { ScriptEnd = row.ScriptEnd };
            }
            return new(names, result, version) { CustomVersions = customVersions, Imports = imports };
        }

        static bool IsPackage(string name) =>
            name.StartsWith('/') && name.LastIndexOf('/') > 1 && !name.EndsWith('/')
            && !name.Contains("//") && name.AsSpan().IndexOfAny("\\:*?\"<>|' ,.&!~\n\r\t@#") < 0;

        static string NormalizeClassPath(string value)
        {
            int quote = value.IndexOf('\'');
            if (quote >= 0 && value.EndsWith('\'') && quote < value.Length - 1)
                value = value[(quote + 1)..^1];
            int dot = value.IndexOf('.');
            return dot > 0 && dot < value.Length - 1 && IsPackage(value[..dot]) ? value : "";
        }

        // AssetRegistry/Private/PackageReader.cpp, ReadPackageDataMain. Blueprint packages
        // also register a generated class. Only use tags from the primary asset itself.
        (string Type, string Parent, string Native) ReadRegistry(int offset, string package, bool hasDependencyOffset)
        {
            Start(offset);
            long dependencyData = -1;
            if (hasDependencyOffset)
            {
                Check(8);
                dependencyData = input.ReadInt64();
                if (dependencyData != -1)
                {
                    Require(dependencyData >= file.Position && dependencyData <= limit);
                    limit = dependencyData;
                }
            }
            int objects = Count(4096), remainingTags = 65536;
            string leaf = package[(package.LastIndexOf('/') + 1)..];
            string fullPath = package + "." + leaf;
            (string, string, string) primary = ("", "", "");
            for (int i = 0; i < objects; i++)
            {
                string path = Text(), type = Text();
                bool match = objects == 1 || path.Equals(leaf, StringComparison.OrdinalIgnoreCase)
                    || path.Equals(fullPath, StringComparison.OrdinalIgnoreCase);
                int tags = Count(remainingTags);
                remainingTags -= tags;
                string parent = "", native = "";
                for (int j = 0; j < tags; j++)
                {
                    string key = Text(match);
                    if (key == "ParentClass") parent = NormalizeClassPath(Text());
                    else if (key == "NativeParentClass") native = NormalizeClassPath(Text());
                    else Text(false);
                }
                if (match) primary = (type, parent, native);
            }
            Require(dependencyData == -1 || file.Position == dependencyData);
            return primary;
        }
    }
}
