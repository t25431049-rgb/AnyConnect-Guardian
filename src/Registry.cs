using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Globalization;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.ComponentModel;
using Microsoft.Win32;
namespace AcRescue {
internal sealed class Field {
    internal readonly string Key,Name,Label,Expected;
    internal readonly bool Software;
    internal Field(string k,string n,string label,string expected){
        Key=k;Name=n;Label=label;Expected=expected;Software=k.StartsWith(@"SOFTWARE\");
    }
    internal string Address {get{return @"HKLM\"+(Software?Key.Replace(@"SOFTWARE\",@"SOFTWARE\WOW6432Node\"):Key)+"  →  "+Name;}}
}
internal static class Config {
    internal const string Product=@"SOFTWARE\Cisco\Cisco Secure Client", Services=@"SYSTEM\CurrentControlSet\Services\";
    internal const string Agent=Services+"csc_vpnagent", Va=Services+"vpnva", Sock=Services+"acsock";
    internal const string Home=@"C:\Program Files (x86)\Cisco\Cisco Secure Client\";
    internal const string Ui=Home+@"UI\csc_ui.exe", AgentFile=Home+"vpnagent.exe";
    internal static readonly string[] Files={AgentFile,Ui,@"C:\Windows\System32\drivers\vpnva64-6.sys",@"C:\Windows\System32\drivers\acsock64.sys"};
    internal const int Start=5, Count=6, All=63;
    internal static string VersionOf(string path) {
        if(!File.Exists(path))return "";
        var v=FileVersionInfo.GetVersionInfo(path);
        return String.Format("{0}.{1}.{2}.{3}",v.FileMajorPart,v.FileMinorPart,v.FileBuildPart,v.FilePrivatePart);
    }
    // Slot order is part of ACR2. Only indices 0..5 can ever be written.
    internal static Field[] Fields(string ui) {
        return new []{
            new Field(Product,"VPNClientInstalled",Lang.T("VPN 安装标记","VPN installed"),"D:1"),
            new Field(Product,"Full Install",Lang.T("完整安装标记","Full installation"),"S:on"),
            new Field(Product,"InstallPathWithSlash",Lang.T("安装目录","Install folder"),"S:"+Home),
            new Field(Product+@"\UI","ExePath",Lang.T("界面程序路径","UI executable"),"S:"+Ui),
            new Field(Product+@"\UI\Setup","Version",Lang.T("界面版本","UI version"),"S:"+ui),
            new Field(Agent,"Start",Lang.T("VPN Agent 启动方式","Agent start mode"),"D:2"),
            new Field(Agent,"ImagePath",Lang.T("Agent 文件路径","Agent executable"),"E:\""+AgentFile+"\""),
            new Field(Agent,"ObjectName",Lang.T("Agent 运行账户","Agent account"),"S:LocalSystem"),
            new Field(Agent,"Type",Lang.T("Agent 服务类型","Agent type"),"D:16"),
            new Field(Agent,"ErrorControl",Lang.T("Agent 错误控制","Agent error control"),"D:1"),
            new Field(Agent,"DependOnService",Lang.T("Agent 依赖","Agent dependencies"),"M:Tcpip"),
            new Field(Agent,"Group",Lang.T("Agent 组","Agent group"),"S:TDI"),
            new Field(Agent,"DelayedAutoStart",Lang.T("Agent 延迟启动","Delayed start"),null),
            new Field(Va,"Start",Lang.T("虚拟网卡启动方式","Adapter start mode"),"D:3"),
            new Field(Va,"Type",Lang.T("虚拟网卡类型","Adapter type"),"D:1"),
            new Field(Va,"ImagePath",Lang.T("虚拟网卡路径","Adapter path"),@"E:\SystemRoot\System32\drivers\vpnva64-6.sys"),
            new Field(Va,"ErrorControl",Lang.T("虚拟网卡错误控制","Adapter error control"),"D:1"),
            new Field(Sock,"Start",Lang.T("网络过滤驱动启动方式","Filter start mode"),"D:3"),
            new Field(Sock,"Type",Lang.T("网络过滤驱动类型","Filter driver type"),"D:1"),
            new Field(Sock,"ImagePath",Lang.T("网络过滤驱动路径","Filter path"),@"E:\SystemRoot\system32\DRIVERS\acsock64.sys"),
            new Field(Sock,"ErrorControl",Lang.T("过滤驱动错误控制","Filter error control"),"D:1"),
            new Field(Product,"OrigNativeDoHSetting",Lang.T("安装时的 DNS 设置标记","Original DNS setting"),null),
            new Field(Product+@"\Upgrades","UpdateComplete",Lang.T("更新完成标记","Update completed"),null)
        };
    }
    internal static void Need(bool value,string why){if(!value)throw new InvalidOperationException(why);}
    internal static string Hex(byte[] bytes){return BitConverter.ToString(bytes).Replace("-","");}
    internal static string Hash(string v){using(var h=SHA256.Create())return Hex(h.ComputeHash(Encoding.UTF8.GetBytes(v)));}
    internal static string HashFile(string p){using(var h=SHA256.Create())using(var f=File.OpenRead(p))return Hex(h.ComputeHash(f));}
    internal static bool Missing(string s){return s=="#"||s=="-";}
    internal static bool Same(string a,string b){return a==b || (Missing(a)&&Missing(b));}
    internal static bool AllowedUndo(int i,string s,Field f) {
        if(i==Start)return s=="D:2"||s=="D:3"||s=="D:4";
        if(Missing(s)||s==f.Expected)return true;
        if(i==0)return s=="D:0";
        if(i==1)return s=="S:off"||s=="S:";
        if(i==4)return System.Text.RegularExpressions.Regex.IsMatch(s,@"\AS:[0-9.]{0,32}\z");
        return s=="S:" || String.Equals(s,f.Expected,StringComparison.OrdinalIgnoreCase);
    }
    internal static string Display(string v,int i,Field f) {
        if(v==null)return Lang.T("无参照","None");
        if(v=="!")return Lang.T("无法读取","Unreadable");
        if(v=="#")return Lang.T("键缺失","Missing key");
        if(v=="-")return Lang.T("无此值","Missing value");
        if(i==Start){ if(v=="D:2")return Lang.T("自动 (2)","Automatic (2)"); if(v=="D:3")return Lang.T("手动 (3)","Manual (3)"); if(v=="D:4")return Lang.T("禁用 (4)","Disabled (4)"); }
        if(v.Length<2)return Lang.T("类型异常","Invalid type");
        if(v.StartsWith("D:"))return "DWORD "+v.Substring(2);
        if(v==f.Expected || AllowedUndo(i,v,f))return v.Length==2?Lang.T("空字符串","Empty string"):v.Substring(2);
        return Lang.T("未知值（内容已隐藏）","Unknown value (hidden)");
    }
    internal static bool Admin {get{return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);}}
}
internal static class SystemStore {
#if TEST
    internal static string TestRoot=@"Software\AcRescue-Test-"+Guid.NewGuid().ToString("N");
    internal static int FailAt=-1;
#endif
    static RegistryKey Open(Field f,bool write,bool create) {
#if TEST
        string key=TestRoot+@"\"+f.Key;
        return create?Registry.CurrentUser.CreateSubKey(key):Registry.CurrentUser.OpenSubKey(key,write);
#else
        using(var root=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,f.Software?RegistryView.Registry32:RegistryView.Registry64)){
            if(write||create) Config.Need(f.Software && (f.Key==Config.Product||f.Key==Config.Product+@"\UI"||f.Key==Config.Product+@"\UI\Setup"),Lang.T("写入范围不符","Write scope mismatch"));
            return create?root.CreateSubKey(f.Key):root.OpenSubKey(f.Key,write);
        }
#endif
    }
    internal static string Read(Field f) {
        using(var k=Open(f,false,false)) {
            if(k==null)return "#";
            if(!k.GetValueNames().Contains(f.Name,StringComparer.OrdinalIgnoreCase))return "-";
            object val=k.GetValue(f.Name,null,RegistryValueOptions.DoNotExpandEnvironmentNames);
            if(val==null)return "!";
            string result;
            switch(k.GetValueKind(f.Name)){
                case RegistryValueKind.String:result="S:"+(string)val;break;
                case RegistryValueKind.ExpandString:result="E:"+(string)val;break;
                case RegistryValueKind.DWord:result="D:"+((int)val).ToString(CultureInfo.InvariantCulture);break;
                case RegistryValueKind.MultiString:result="M:"+String.Join("\0",(string[])val);break;
                case RegistryValueKind.QWord:result="Q:"+((long)val).ToString(CultureInfo.InvariantCulture);break;
                case RegistryValueKind.Binary:result="B:"+Convert.ToBase64String((byte[])val);break;
                default:return "!";
            }
            return result.Length<=4096?result:"!";
        }
    }
    internal static void Write(int i,Field f,string v) {
        Config.Need(i>=0&&i<Config.Count,Lang.T("写入超出范围","Outside write scope"));
#if TEST
        if(i==FailAt){FailAt=-1;throw new IOException(Lang.T("模拟写入中断","Simulated write failure"));}
#else
        Config.Need(Config.Admin,Lang.T("需要同一账户的管理员授权","Elevate using the same Windows account"));
        if(i==Config.Start){
            Config.Need(Config.AllowedUndo(i,v,f),Lang.T("未知启动方式","Unknown start mode"));
            SetStart(UInt32.Parse(v.Substring(2),CultureInfo.InvariantCulture));return;
        }
#endif
        if(Config.Missing(v)){
            using(var key=Open(f,true,false)){ if(key!=null)key.DeleteValue(f.Name,false); }
            return;
        }
        using(var key=Open(f,true,true)){
            string value=v.Substring(2);
            switch(v.Substring(0,2)){
                case "S:": key.SetValue(f.Name,value,RegistryValueKind.String);break;
                case "D:": key.SetValue(f.Name,Int32.Parse(value,CultureInfo.InvariantCulture),RegistryValueKind.DWord);break;
                case "E:": key.SetValue(f.Name,value,RegistryValueKind.ExpandString);break;
                case "B:": key.SetValue(f.Name,Convert.FromBase64String(value),RegistryValueKind.Binary);break;
                case "Q:": key.SetValue(f.Name,Int64.Parse(value,CultureInfo.InvariantCulture),RegistryValueKind.QWord);break;
                case "M:": key.SetValue(f.Name,value.Length==0?new string[0]:value.Split('\0'),RegistryValueKind.MultiString);break;
                default:throw new InvalidOperationException(Lang.T("不能写回该数据类型","Cannot restore this data type"));
            }
            key.Flush();
        }
    }
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern IntPtr OpenSCManager(string host,string database,uint access);
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern IntPtr OpenService(IntPtr mgr,string name,uint access);
    [DllImport("advapi32.dll",SetLastError=true)] static extern bool CloseServiceHandle(IntPtr h);
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool ChangeServiceConfig(IntPtr service,uint type,uint start,uint error,string path,string group,IntPtr tag,string deps,string account,string password,string name);
    static void SetStart(uint start) {
        Config.Need(start>=2 && start<=4,Lang.T("不支持的服务配置","Unsupported service settings"));
        var mgr=OpenSCManager(null,null,1);
        if(mgr==IntPtr.Zero)throw new Win32Exception();
        try{
            var svc=OpenService(mgr,"csc_vpnagent",2);
            if(svc==IntPtr.Zero)throw new Win32Exception();
            try{
                if(!ChangeServiceConfig(svc,UInt32.MaxValue,start,UInt32.MaxValue,null,null,IntPtr.Zero,null,null,null,null))throw new Win32Exception();
            }finally{CloseServiceHandle(svc);}
        }finally{CloseServiceHandle(mgr);}
    }
}
}
