using System.Runtime.InteropServices;

namespace NexusStudio;

internal static class RecycleBin {
    const uint Silent=0x4,NoConfirmation=0x10,NoErrorUi=0x400,NoConnectedElements=0x2000;
    const uint RecycleOnDelete=0x80000,EarlyFailure=0x100000;
    const int Abort=unchecked((int)0x80004004);
    static readonly Guid ShellItem=new("43826d1e-e718-42ee-bc55-a1e261c37bfe");
    static readonly Guid FileOperation=new("3ad05575-8857-4850-9277-11b85bdb8e09");

    // Use the exact PIDL returned by PostDeleteItem. Several recycled items
    // can have the same original path, even with the same deletion timestamp.
    public static string Send(string fullPath){
        var sink=new Progress(null);
        Run(fullPath,null,sink);
        if(Path.Exists(fullPath))throw new IOException("未能移入回收站，请刷新目录检查");
        return sink.Token;
    }

    public static void Restore(string recycleToken,string originalPath){
        if(string.IsNullOrEmpty(recycleToken))throw new IOException("请从 Windows 回收站手动还原");
        if(Path.Exists(originalPath))throw new IOException("原位置已有同名项目，未覆盖");
        var sink=new Progress(originalPath);
        Run(originalPath,Convert.FromBase64String(recycleToken),sink);
        if(!Path.Exists(originalPath))throw new IOException("未能在原位置还原，请检查回收站");
    }

    // The serialized PIDL lives exclusively in the native application's undo
    // history. Never accept a PIDL from WebView content or search by filename.
    static void Run(string path,byte[]? pidl,Progress sink){
        var op=(IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(FileOperation,true)!)!;
        nint source=0,parent=0;
        try{
            const uint common=Silent|NoErrorUi|EarlyFailure|NoConnectedElements;
            if(pidl==null){
                op.SetOperationFlags(common|RecycleOnDelete|NoConfirmation);
                SHCreateItemFromParsingName(path,0,in ShellItem,out source);
                op.DeleteItem(source,sink);
            }else{
                op.SetOperationFlags(common);
                SHCreateItemFromIDList(pidl,in ShellItem,out source);
                SHCreateItemFromParsingName(Path.GetDirectoryName(path)!,0,in ShellItem,out parent);
                op.MoveItem(source,parent,Path.GetFileName(path),sink);
            }
            int hr=op.PerformOperations();
            op.GetAnyOperationsAborted(out var aborted);
            if(aborted||hr<0||!sink.Completed){
                if(sink.Failure<0)hr=sink.Failure;
                var reason=pidl==null?"Windows 无法将此项移入回收站，已停止删除":"无法还原，请检查回收站和原位置";
                throw new IOException($"{reason} (0x{hr:X8})");
            }
        }catch(COMException ex){
            throw new IOException(pidl==null?"移入回收站失败。"+ex.Message:"回收站项目不可用。"+ex.Message,ex);
        }finally{
            if(source!=0)Marshal.Release(source);
            if(parent!=0)Marshal.Release(parent);
            Marshal.ReleaseComObject(op);
        }
    }

    [ComVisible(true),ClassInterface(ClassInterfaceType.None)]
    public sealed class Progress(string? restorePath):IProgressSink {
        internal string Token="";
        internal bool Completed;
        internal int Failure;

        public int PreDeleteItem(uint flags,nint item){
            const uint RecycleIfPossible=0x80;
            // Veto any permanent-delete fallback before the Shell touches it.
            return restorePath==null&&(flags&RecycleIfPossible)!=0?0:Abort;
        }
        public int PostDeleteItem(uint flags,nint item,int hr,nint recycled){
            if(hr<0||recycled==0){Failure=hr;return Abort;}
            Completed=true;
            nint pidl=0;
            try{
                if(SHGetIDListFromObject(recycled,out pidl)<0||pidl==0)return 0;
                var bytes=new byte[ILGetSize(pidl)];
                Marshal.Copy(pidl,bytes,0,bytes.Length);
                Token=Convert.ToBase64String(bytes);
            }finally{Marshal.FreeCoTaskMem(pidl);}
            return 0;
        }
        public int PreMoveItem(uint flags,nint item,nint parent,nint name){
            const uint RenameExisting=1,OverwriteExisting=2;
            return restorePath!=null&&!Path.Exists(restorePath)&&(flags&(RenameExisting|OverwriteExisting))==0?0:Abort;
        }
        public int PostMoveItem(uint flags,nint item,nint parent,nint name,int hr,nint created){
            if(hr<0){Failure=hr;return Abort;}
            Completed=true;
            return 0;
        }
        public int StartOperations()=>0;
        public int FinishOperations(int hr)=>0;
        public int PreRenameItem(uint flags,nint item,nint name)=>0;
        public int PostRenameItem(uint flags,nint item,nint name,int hr,nint created)=>0;
        public int PreCopyItem(uint flags,nint item,nint parent,nint name)=>0;
        public int PostCopyItem(uint flags,nint item,nint parent,nint name,int hr,nint created)=>0;
        public int PreNewItem(uint flags,nint parent,nint name)=>0;
        public int PostNewItem(uint flags,nint parent,nint name,nint template,uint attributes,int hr,nint created)=>0;
        public int UpdateProgress(uint total,uint done)=>0;
        public int ResetTimer()=>0;
        public int PauseTimer()=>0;
        public int ResumeTimer()=>0;
    }

    [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,PreserveSig=false)]
    static extern void SHCreateItemFromParsingName(string path,nint context,in Guid iid,out nint item);
    [DllImport("shell32.dll",PreserveSig=false)]
    static extern void SHCreateItemFromIDList([In] byte[] pidl,in Guid iid,out nint item);
    [DllImport("shell32.dll")]
    static extern int SHGetIDListFromObject(nint item,out nint pidl);
    [DllImport("shell32.dll")]
    static extern uint ILGetSize(nint pidl);

    [ComImport,Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFileOperation {
        void Advise(nint sink,out uint cookie);
        void Unadvise(uint cookie);
        void SetOperationFlags(uint flags);
        void SetProgressMessage(nint message);
        void SetProgressDialog(nint dialog);
        void SetProperties(nint properties);
        void SetOwnerWindow(nint window);
        void ApplyPropertiesToItem(nint item);
        void ApplyPropertiesToItems(nint items);
        void RenameItem(nint item,nint name,nint sink);
        void RenameItems(nint items,nint name);
        void MoveItem(nint item,nint parent,[MarshalAs(UnmanagedType.LPWStr)] string name,IProgressSink sink);
        void MoveItems(nint items,nint parent);
        void CopyItem(nint item,nint parent,nint name,nint sink);
        void CopyItems(nint items,nint parent);
        void DeleteItem(nint item,IProgressSink sink);
        void DeleteItems(nint items);
        void NewItem(nint parent,uint attributes,nint name,nint template,nint sink);
        [PreserveSig]int PerformOperations();
        void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool aborted);
    }

    [ComVisible(true),Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IProgressSink {
        [PreserveSig]int StartOperations();
        [PreserveSig]int FinishOperations(int hr);
        [PreserveSig]int PreRenameItem(uint flags,nint item,nint name);
        [PreserveSig]int PostRenameItem(uint flags,nint item,nint name,int hr,nint created);
        [PreserveSig]int PreMoveItem(uint flags,nint item,nint parent,nint name);
        [PreserveSig]int PostMoveItem(uint flags,nint item,nint parent,nint name,int hr,nint created);
        [PreserveSig]int PreCopyItem(uint flags,nint item,nint parent,nint name);
        [PreserveSig]int PostCopyItem(uint flags,nint item,nint parent,nint name,int hr,nint created);
        [PreserveSig]int PreDeleteItem(uint flags,nint item);
        [PreserveSig]int PostDeleteItem(uint flags,nint item,int hr,nint recycled);
        [PreserveSig]int PreNewItem(uint flags,nint parent,nint name);
        [PreserveSig]int PostNewItem(uint flags,nint parent,nint name,nint template,uint attributes,int hr,nint created);
        [PreserveSig]int UpdateProgress(uint total,uint done);
        [PreserveSig]int ResetTimer();
        [PreserveSig]int PauseTimer();
        [PreserveSig]int ResumeTimer();
    }
}
