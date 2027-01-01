using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Security.Principal;
using System.ServiceProcess;
using Microsoft.Win32;
namespace AcRescue {
internal sealed class Live {
    internal string Machine="",Binary="",Version="",UI="",AgentStatus=Lang.T("未知","Unknown"),DriverStatus="",FileIssue="";
    internal bool Running, ServicePresent, Offline, AdapterKnown, AdapterExists, Address, DriverOk;
    internal string ScmStart="";
    internal Field[] Fields;
    internal string[] Values;
    internal string AdapterText { get {return !AdapterKnown?Lang.T("状态未知","Unknown"):!AdapterExists?Lang.T("未检测到网卡","No adapter found"):Offline?Lang.T("未启用","Inactive"):Address?Lang.T("已启用，有地址","Active with IP address"):Lang.T("状态待确认","Pending");} }
    internal static Live Capture(){
        var s=new Live();
        try{
            using(var k=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,RegistryView.Registry64))
            using(var c=k.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography")){
                var id=(string)c.GetValue("MachineGuid");
                Config.Need(!String.IsNullOrEmpty(id),Lang.T("设备标识不可用","Device ID unavailable"));
                s.Machine=Config.Hash("AcRescue.v1/"+id+"/"+WindowsIdentity.GetCurrent().User.Value);
            }
        }catch{}
        try{
            s.Version=Config.VersionOf(Config.AgentFile); s.UI=Config.VersionOf(Config.Ui);
            var hashes=new List<string>();
            foreach(var p in Config.Files){
                if(!File.Exists(p))throw new IOException(Path.GetFileName(p)+Lang.T(" 缺失或无法访问"," missing or inaccessible"));
                hashes.Add(Config.HashFile(p));
            }
            s.Binary=Config.Hash(String.Join("/",hashes));
        }catch(Exception ex){s.FileIssue=ex.Message;}
        s.Fields=Config.Fields(s.UI);
        s.Values=s.Fields.Select(f=>{try{return SystemStore.Read(f);}catch{return "!";}}).ToArray();
        try{
            using(var sc=new ServiceController("csc_vpnagent")){
                var st=sc.Status;
                s.Running=st==ServiceControllerStatus.Running;
                s.AgentStatus=s.Running?Lang.T("正在运行","Running"):st==ServiceControllerStatus.Stopped?Lang.T("已停止","Stopped"):st.ToString();
                s.ScmStart="D:"+(int)sc.StartType;
                s.ServicePresent=st==ServiceControllerStatus.Running||st==ServiceControllerStatus.Stopped;
            }
        }catch{ s.AgentStatus=Lang.T("缺失或无读取权限","Missing or inaccessible"); }
        s.DriverOk=true;
        foreach(string name in new[]{"vpnva","acsock"}){
            s.DriverStatus+=name+" ";
            try{using(var sc=new ServiceController(name)){
                var status=sc.Status;
                s.DriverStatus+=status==ServiceControllerStatus.Running?Lang.T("运行中  ","running  "):status==ServiceControllerStatus.Stopped?Lang.T("已停止  ","stopped  "):status+"  ";
                if((int)sc.StartType!=3)s.DriverOk=false;
            }}catch{s.DriverOk=false;s.DriverStatus+=Lang.T("未注册或不可读  ","not available  ");}
        }
        try{
            var adapters=NetworkInterface.GetAllNetworkInterfaces().Where(n=>
                n.Description.IndexOf("Cisco AnyConnect Virtual Miniport",StringComparison.OrdinalIgnoreCase)>=0 &&
                n.Description.IndexOf("Filter-",StringComparison.OrdinalIgnoreCase)<0).ToArray();
            s.AdapterExists=adapters.Length>0;
            s.Offline=adapters.All(n=>n.OperationalStatus==OperationalStatus.Down||n.OperationalStatus==OperationalStatus.NotPresent||n.OperationalStatus==OperationalStatus.LowerLayerDown);
            s.Address=adapters.Any(n=>n.OperationalStatus==OperationalStatus.Up&&n.GetIPProperties().UnicastAddresses.Any(a=>!a.Address.IsIPv6LinkLocal && !a.Address.ToString().StartsWith("169.254.")));
            s.AdapterKnown=true;
        }catch{s.Offline=false;}
        return s;
    }
    internal string Block {
        get{
            if(Machine=="")return Lang.T("无法确认当前电脑或账户。","Cannot verify this machine or account.");
            if(Binary==""||!Version.StartsWith("5.1.")||!UI.StartsWith("5.1."))return Lang.T("本工具需要完整的本机 5.1 安装。","Requires a matching 5.1 installation. ")+FileIssue;
            if(Values.Any(v=>v=="!"))return Lang.T("部分注册表项不可读或格式不受支持。","Unsupported or unreadable registry values.");
            if(!ServicePresent||!DriverOk)return Lang.T("服务或驱动未注册、不可读或配置不符。请先检查 Cisco 安装。","Check the Cisco installation. Service or driver settings are unavailable or unexpected.");
            for(int i=Config.Count;i<Fields.Length;i++)
                if(Fields[i].Expected!=null&&!String.Equals(Values[i],Fields[i].Expected,StringComparison.OrdinalIgnoreCase))return Fields[i].Label+Lang.T(" 与本机安装类型不符。请先核查服务和驱动。"," differs from this installation profile. Check services and drivers.");
            if(Values[12]!="-" && Values[12]!="D:0")return Lang.T("服务延迟启动状态不符，请先检查服务配置。","Check the delayed start configuration.");
            return "";
        }
    }
    internal string BackupBlock {
        get{
            if(Block!="")return Block;
            if(!Running || !AdapterExists || !AdapterKnown)return Lang.T("需要能识别虚拟网卡，且 VPN Agent 正在运行。","A detectable adapter and running VPN Agent are required.");
            if(ScmStart!="D:2")return Lang.T("VPN Agent 未配置为自动启动。","VPN Agent is not set to Automatic.");
            for(int i=0;i<Config.Count;i++)if(Values[i]!=Fields[i].Expected)return Fields[i].Label+Lang.T(" 与本机安装预期不符。"," differs from the installation profile.");
            return "";
        }
    }
}

internal sealed class Snapshot {
    internal string ID,Machine,Binary,Version,UI;
    internal bool Undo;
    internal int Mask;
    internal DateTime Created;
    internal string[] Values;
    internal static Snapshot From(Live s,bool undo,int mask){
        return new Snapshot{ID=Guid.NewGuid().ToString("N"),Machine=s.Machine,Binary=s.Binary,Version=s.Version,UI=s.UI,
            Undo=undo,Mask=mask,Created=DateTime.UtcNow,Values=(string[])s.Values.Clone()};
    }
    internal bool Compatible(Live s){return Machine==s.Machine && Binary==s.Binary && Version==s.Version && UI==s.UI && Binary!="";}
    public override string ToString(){return (Undo?Lang.T("操作前  ","Before  "):Lang.T("已备份  ","Saved  "))+Created.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss")+"   ·   "+Version;}
    internal byte[] Encode() {
        using(var stream=new MemoryStream())using(var w=new BinaryWriter(stream,Encoding.UTF8)){
            w.Write("ACR2");w.Write(ID);w.Write(Created.Ticks);w.Write(Machine);w.Write(Binary);w.Write(Version);w.Write(UI);
            w.Write(Undo);w.Write(Mask);w.Write(Values.Length);
            foreach(var v in Values)w.Write(v);
            w.Flush();return stream.ToArray();
        }
    }
    internal static Snapshot Decode(byte[] bytes) {
        using(var stream=new MemoryStream(bytes))using(var r=new BinaryReader(stream,Encoding.UTF8)){
            Config.Need(r.ReadString()=="ACR2",Lang.T("不是本版本的备份","Unsupported snapshot format"));
            var b=new Snapshot{ID=r.ReadString(),Created=new DateTime(r.ReadInt64(),DateTimeKind.Utc),Machine=r.ReadString(),Binary=r.ReadString(),Version=r.ReadString(),UI=r.ReadString(),Undo=r.ReadBoolean(),Mask=r.ReadInt32()};
            var fields=Config.Fields(b.UI);
            Config.Need(b.Mask>0&&b.Mask<=Config.All&&r.ReadInt32()==fields.Length&&b.Version.Length<=32&&b.UI.Length<=32,Lang.T("备份格式异常","Invalid backup format"));
            b.Values=fields.Select(f=>r.ReadString()).ToArray();
            Config.Need(stream.Position==stream.Length && b.Values.All(v=>v.Length<=4096 && v!="!"),Lang.T("备份内容异常","Invalid backup contents"));
            if(!b.Undo){
                Config.Need(b.Mask==Config.All,Lang.T("备份范围不完整","Incomplete backup"));
                for(int i=0;i<Config.Count;i++) Config.Need(b.Values[i]==fields[i].Expected,Lang.T("备份数据与安装方案不一致","The backup does not match this installation profile"));
            }
            return b;
        }
    }
}
internal static class Vault {
    internal static string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CampusVPNRescue","Vault");
    static readonly byte[] Entropy=Encoding.UTF8.GetBytes("CampusVPNRescue.v2.CurrentUser");
    internal static string FileFor(string id) {
        Guid guid;
        Config.Need(Guid.TryParseExact(id,"N",out guid),Lang.T("无效备份编号","Invalid backup identifier"));
        return Path.Combine(Folder,guid.ToString("N")+".acv");
    }
    internal static Snapshot Load(string id) {
        var p=FileFor(id);
        Config.Need(new FileInfo(p).Length<=512*1024,Lang.T("备份文件过大","Backup too large"));
        var b=Snapshot.Decode(ProtectedData.Unprotect(File.ReadAllBytes(p),Entropy,DataProtectionScope.CurrentUser));
        Config.Need(b.ID==id,Lang.T("备份编号不匹配","Backup identifier mismatch"));
        return b;
    }
    internal static Snapshot Manual(){
        Directory.CreateDirectory(Path.GetDirectoryName(Folder));
        using(var file=new FileStream(Path.Combine(Path.GetDirectoryName(Folder),"backup.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)){
            return Save(Live.Capture(),false,Config.All);
        }
    }
    internal static Snapshot Save(Live s,bool undo,int mask){
        if(!undo)Config.Need(s.BackupBlock=="",s.BackupBlock);
        var b=Snapshot.From(s,undo,mask);
        var plain=b.Encode();
        var data=ProtectedData.Protect(plain,Entropy,DataProtectionScope.CurrentUser);
        Directory.CreateDirectory(Folder);
        var file=FileFor(b.ID);
        string temp=file+".tmp";
        using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
            stream.Write(data,0,data.Length); stream.Flush(true);
        }
        File.Move(temp,file);
        Config.Need(Load(b.ID).Encode().SequenceEqual(plain),Lang.T("备份回读不符，操作中止。","Backup verification failed. Operation stopped."));
        return b;
    }
    internal static List<Snapshot> List(Live s,out int bad){
        var result=new List<Snapshot>();bad=0;
        if(Directory.Exists(Folder)){
            foreach(var file in Directory.GetFiles(Folder,"*.acv")){
                try{var b=Load(Path.GetFileNameWithoutExtension(file)); if(b.Machine==s.Machine)result.Add(b);else bad++;}catch{bad++;}
            }
        }
        return result.OrderByDescending(x=>x.Created).ToList();
    }
}

}
