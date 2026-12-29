namespace NexusStudio;

// An asset-local snapshot of the editor's K2 and animation wires. Export indices identify nodes.
// Pin numbers in the response are offsets into each node's own ordered pin list.
internal sealed record UeBlueprint(string Index,int Asset,UeBlueprint.Graph[] Graphs,
    int Skipped,int Unverified,string[] Notices) {
    internal record Graph(int Id,string Name,Node[] Nodes,Wire[] Links);
    internal record Node(int Id,string Name,string Kind,string Member,int X,int Y,bool Disabled,Port[] Pins,
        string Owner="",bool SelfContext=false,int Target=0);
    internal record Port(string Name,bool Output,string Category,string Value,int References);
    internal record Wire(int From,int Output,int To,int Input,bool Exec);

    internal static UeBlueprint Read(UeGraph index,int asset) {
        if((uint)asset>=index.Nodes.Count||index.Nodes[asset].Type!="bp")
            throw new InvalidDataException("请选择本次索引中的蓝图文件");
        string path=index.Locate(asset);
        using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        var table=UeExports.Read(path);
        var groups=new Dictionary<int,List<Node>>();
        var pins=new Dictionary<int,UePin[]>();
        var notices=new List<string>();
        int skipped=0,unverified=0,pinCount=0,referenceCount=0;
        long total=0;
        foreach(var obj in table.Objects){
            if(!obj.ClassName.StartsWith("K2Node_",StringComparison.Ordinal)&&
                !obj.ClassName.StartsWith("AnimGraphNode_",StringComparison.Ordinal))continue;
            if(pins.Count+skipped>=5000)throw new InvalidDataException("蓝图超过 5,000 个节点，无法展开");
            if((total+=obj.Size)>64*1024*1024)throw new InvalidDataException("蓝图节点数据超过 64 MiB");
            try{
                if(obj.Outer<=0||obj.Outer>table.Objects.Length||
                    !table.Objects[obj.Outer-1].ClassName.Contains("Graph",StringComparison.Ordinal))
                    throw new InvalidDataException("未找到所属图表");
                if(obj.Size<=0||obj.Size>4*1024*1024||obj.Offset<0||obj.Offset>file.Length-obj.Size)
                    throw new InvalidDataException("节点长度或偏移超出范围");
                var bytes=new byte[obj.Size];
                file.Position=obj.Offset;
                file.ReadExactly(bytes);
                var prop=UeNodeProperties.Read(bytes,table.Names,table.Version);
                if(obj.ScriptEnd>0&&prop.PinsOffset-obj.ScriptEnd is not (4 or 20))
                    throw new InvalidDataException("节点属性长度与导出表不一致");
                var list=UePins.Read(bytes,prop.PinsOffset,table.Names,table.Version,obj.Index,table.CustomVersions);
                pinCount+=list.Length;
                referenceCount+=list.Sum(p=>p.Links.Length);
                if(pinCount>60000||referenceCount>120000)
                    throw new InvalidOperationException("引脚或连接过多，无法展开此蓝图");
                if(!groups.TryGetValue(obj.Outer,out var nodes))groups.Add(obj.Outer,nodes=[]);
                pins.Add(obj.Index,list);
                string member=prop.Member.Length>0?prop.Member:table.ObjectName(prop.Target);
                nodes.Add(new(obj.Index,obj.Name,obj.ClassName,member,prop.X,prop.Y,prop.Disabled,
                    list.Select(p=>new Port(p.Name,p.Output,p.Category,p.DefaultValue,p.Links.Distinct().Count())).ToArray(),
                    table.ObjectName(prop.Owner),prop.SelfContext,prop.Target));
            }catch(Exception ex)when(ex is InvalidDataException or EndOfStreamException or OverflowException){
                skipped++;
                if(notices.Count<5)notices.Add(obj.Name+" · "+ex.Message);
            }
        }
        var graphs=new List<Graph>();
        foreach(var (owner,nodes) in groups){
            var links=Connect(nodes,pins,out int rejected);
            unverified+=rejected;
            graphs.Add(new(owner,table.Objects[owner-1].Name,[..nodes],links));
        }
        return new(index.Id,asset,[..graphs],skipped,unverified,[..notices]);
    }

    internal static Wire[] Connect(List<Node> nodes,Dictionary<int,UePin[]> pins,out int rejected) {
        // LinkedTo stores (owning export, pin GUID). Require a reciprocal reference
        // and opposite directions in the same graph. Never join by name or position.
        var lookup=new Dictionary<(int,Guid),int>();
        var references=new HashSet<(int Node,Guid Pin,int Other,Guid Target)>();
        rejected=0;
        foreach(var node in nodes){
            var list=pins[node.Id];
            for(int n=0;n<list.Length;n++){
                var pin=list[n];
                if(pin.Id==Guid.Empty||!lookup.TryAdd((node.Id,pin.Id),n))lookup[(node.Id,pin.Id)]=-1;
                foreach(var (other,target) in pin.Links)references.Add((node.Id,pin.Id,other,target));
            }
        }
        var result=new List<Wire>();
        foreach(var (node,pin,other,target) in references){
            if(!lookup.TryGetValue((node,pin),out int a)||a<0||!lookup.TryGetValue((other,target),out int b)||b<0||
                !references.Contains((other,target,node,pin))){rejected++;continue;}
            var src=pins[node][a];
            var dst=pins[other][b];
            bool exec=src.Category.Equals("exec",StringComparison.OrdinalIgnoreCase);
            if(src.Output==dst.Output||exec!=dst.Category.Equals("exec",StringComparison.OrdinalIgnoreCase)){
                rejected++;continue;
            }
            if(src.Output)result.Add(new(node,a,other,b,exec));
        }
        return result.OrderBy(w=>w.From).ThenBy(w=>w.Output).ThenBy(w=>w.To).ThenBy(w=>w.Input).ToArray();
    }
}
