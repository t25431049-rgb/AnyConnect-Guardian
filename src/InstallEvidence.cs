using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Win32;
namespace AcRescue {

// The installer database is evidence, never an executable repair command.
// Values are matched against a fixed schema. No MSI string becomes a command,
// service path, registry path or arbitrary replacement value.
internal sealed class InstallEvidence {
    internal const string Vendor="Cisco Systems, Inc.",Product="Cisco Secure Client - AnyConnect VPN";
    internal bool Registered,Package,Restricted,AgentSigned,UiSigned,Updating;
    internal int Proven;
    internal string Identity="";
    internal static bool PlainFile(string path){
        if(!File.Exists(path))return false;
        for(string p=path;p!=null;p=Path.GetDirectoryName(p))
            if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)return false;
        return true;
    }
    internal static bool BroadWrite(RegistrySecurity acl){
        const RegistryRights write=RegistryRights.SetValue|RegistryRights.CreateSubKey|RegistryRights.TakeOwnership|RegistryRights.ChangePermissions|RegistryRights.Delete;
        if(!acl.AreAccessRulesCanonical)return true;
        foreach(RegistryAccessRule r in acl.GetAccessRules(true,true,typeof(SecurityIdentifier))){
            string id=r.IdentityReference.Value;
            if((r.PropagationFlags&PropagationFlags.InheritOnly)==0 && r.AccessControlType==AccessControlType.Allow &&
                (id=="S-1-1-0"||id=="S-1-5-11"||id=="S-1-5-32-545") && (r.RegistryRights&write)!=0)return true;
        }
        return false;
    }
    internal static bool AclOk(Live s,out int missing){
        missing=0;
        try{
            foreach(string key in new[]{@"SOFTWARE\Cisco",Config.Product,Config.Product+@"\UI",Config.Product+@"\UI\Setup",Config.Agent,Config.Va,Config.Sock}){
                using(var root=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,key.StartsWith("SOFTWARE")?RegistryView.Registry32:RegistryView.Registry64))
                using(var k=root.OpenSubKey(key,false)){
                    if(k==null){
                        if(!key.StartsWith(Config.Product,StringComparison.Ordinal))return false;
                        missing++; continue;
                    }
                    if(BroadWrite(k.GetAccessControl(AccessControlSections.Access)))return false;
                }
            }
            return !s.Values.Contains("!");
        }catch{return false;}
    }
    internal static bool Installing(Live s){
        if(s.Values[22]!="D:1"&&!Config.Missing(s.Values[22]))return true;
        try{
            foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32})
            using(var root=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,view))
            using(var k=root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Installer\InProgress",false))
                if(k!=null)return true;
            return false;
        }catch{return true;}
    }
    internal static InstallEvidence Read(Live s){
        var info=new InstallEvidence();
        info.Updating=Installing(s);
        info.AgentSigned=PublisherCheck.Verify(Config.AgentFile,s.Version);
        info.UiSigned=PublisherCheck.Verify(Config.Ui,s.UI);
        try{info.InspectMsi(s);}catch{info.Package=false;info.Proven=0;}
        return info;
    }

    [DllImport("msi.dll",CharSet=CharSet.Unicode)] static extern int MsiQueryProductState(string code);
    [DllImport("msi.dll",CharSet=CharSet.Unicode)] static extern uint MsiGetProductInfo(string code,string name,StringBuilder buffer,ref uint length);
    [DllImport("msi.dll",CharSet=CharSet.Unicode)] static extern uint MsiQueryComponentState(string code,string sid,uint context,string component,out int state);
    [DllImport("msi.dll",CharSet=CharSet.Unicode)] static extern uint MsiOpenDatabase(string file,IntPtr mode,out uint db);
    [DllImport("msi.dll",CharSet=CharSet.Unicode)] static extern uint MsiDatabaseOpenView(uint db,string sql,out uint view);
    [DllImport("msi.dll")] static extern uint MsiViewExecute(uint view,uint param);
    [DllImport("msi.dll")] static extern uint MsiViewFetch(uint view,out uint record);
    [DllImport("msi.dll",CharSet=CharSet.Unicode)] static extern uint MsiRecordGetString(uint record,uint field,StringBuilder value,ref uint len);
    [DllImport("msi.dll")] static extern uint MsiCloseHandle(uint handle);

    static string Info(string code,string property){
        var buf=new StringBuilder(512);uint length=(uint)buf.Capacity;
        return MsiGetProductInfo(code,property,buf,ref length)==0?buf.ToString():"";
    }
    static void Query(uint db,string sql,int cols,Action<string[]> next){
        uint view;
        if(MsiDatabaseOpenView(db,sql,out view)!=0)throw new InvalidDataException();
        try{
            if(MsiViewExecute(view,0)!=0)throw new InvalidDataException();
            for(int count=0;count<5000;count++){
                uint record;uint rc=MsiViewFetch(view,out record);
                if(rc==259)return;
                if(rc!=0)throw new InvalidDataException();
                try{
                    var row=new string[cols];
                    for(int i=0;i<cols;i++){
                        var b=new StringBuilder(4096);uint size=4096;
                        if(MsiRecordGetString(record,(uint)i+1,b,ref size)!=0)throw new InvalidDataException();
                        row[i]=b.ToString();
                    }
                    next(row);
                }finally{MsiCloseHandle(record);}
            }
            throw new InvalidDataException();
        }finally{MsiCloseHandle(view);}
    }
    internal static int MatchRow(string[] row,string ui){
        if(row.Length!=5 || (row[0]!="2"&&row[0]!="-1"))return 0;
        string key=row[1].Replace("[ProductDirectory]","Cisco Secure Client");
        string field=row[2],value=row[3];
        if(String.Equals(key,Config.Product,StringComparison.OrdinalIgnoreCase)){
            if(field=="VPNClientInstalled"&&value=="#1")return 1;
            if(field=="Full Install"&&value=="on")return 2;
            if(field=="InstallPathWithSlash"&&value=="[APPDIR]")return 4;
        }
        if(String.Equals(key,Config.Product+@"\UI",StringComparison.OrdinalIgnoreCase)&&field=="ExePath"
            && Regex.IsMatch(value,@"\A\[UIFolder(?:\.[0-9a-fA-F_]{36})?\]csc_ui\.exe\z"))return 8;
        if(String.Equals(key,Config.Product+@"\UI\Setup",StringComparison.OrdinalIgnoreCase)&&field=="Version"&&value==ui)return 16;
        return 0;
    }
    void InspectMsi(Live s){
        string code=null;
        using(var root=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,RegistryView.Registry32))
        using(var all=root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",false)){
            if(all==null)return;
            foreach(string name in all.GetSubKeyNames()){
                Guid id;
                if(!Guid.TryParseExact(name,"B",out id))continue;
                using(var item=all.OpenSubKey(name,false)){
                    if(item==null||Convert.ToString(item.GetValue("DisplayName")).Trim()!=Product||
                        Convert.ToString(item.GetValue("Publisher"))!=Vendor||Convert.ToString(item.GetValue("WindowsInstaller"))!="1")continue;
                    if(MsiQueryProductState(name)!=5)continue;
                    if(code!=null)return; // conflicting installed products
                    code=name;
                    Restricted=Convert.ToString(item.GetValue("NoRepair"))=="1"&&Convert.ToString(item.GetValue("NoModify"))=="1";
                }
            }
        }
        if(code==null||Info(code,"InstalledProductName")!=Product||Info(code,"Publisher")!=Vendor||
            Info(code,"VersionString")!=s.Version||!String.Equals(Info(code,"InstallLocation"),Config.Home,StringComparison.OrdinalIgnoreCase))return;
        Registered=true;
        string cache=Info(code,"LocalPackage");
        string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"Installer");
        if(!String.Equals(Path.GetDirectoryName(cache),folder,StringComparison.OrdinalIgnoreCase)||
            !String.Equals(Path.GetExtension(cache),".msi",StringComparison.OrdinalIgnoreCase)||!PlainFile(cache))return;
        uint db;
        if(MsiOpenDatabase(cache,IntPtr.Zero,out db)!=0)return; // MSIDBOPEN_READONLY
        try{
            var props=new System.Collections.Generic.Dictionary<string,string>();
            Query(db,"SELECT `Property`, `Value` FROM `Property`",2,row=>props[row[0]]=row[1]);
            if(props["ProductCode"]!=code||props["ProductName"]!=Product||props["Manufacturer"]!=Vendor||
                props["ProductVersion"]!=s.Version||props["ProductDirectory"]!="Cisco Secure Client")return;
            int mask=0;
            Query(db,"SELECT `Registry`.`Root`, `Registry`.`Key`, `Registry`.`Name`, `Registry`.`Value`, `Component`.`ComponentId` FROM `Registry`, `Component` WHERE `Registry`.`Component_`=`Component`.`Component`",5,row=>{
                int bit=MatchRow(row,s.UI);int state;Guid component;
                if(bit==0||!Guid.TryParseExact(row[4],"B",out component))return;
                if(MsiQueryComponentState(code,null,4,row[4],out state)==0&&state==3)mask|=bit;
            });
            Identity=Config.Hash(code+"|"+s.Version+"|"+s.UI+"|"+mask);
            Proven=mask;Package=true;
        }finally{MsiCloseHandle(db);}
    }
}

internal static class PublisherCheck {
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct TrustFile {internal uint Size; [MarshalAs(UnmanagedType.LPWStr)]internal string File;internal IntPtr Handle,Subject;}
    [StructLayout(LayoutKind.Sequential)]
    struct TrustData {
        internal uint Size;internal IntPtr Policy,Sip;
        internal uint UI,Revocation,Choice;internal IntPtr Info;
        internal uint Action;internal IntPtr State,Url;internal uint Options,Context;internal IntPtr Signature;
    }
    [DllImport("wintrust.dll",ExactSpelling=true)]
    static extern int WinVerifyTrust(IntPtr window,ref Guid action,ref TrustData data);
    static bool Trusted(string path){
        var file=new TrustFile{Size=(uint)Marshal.SizeOf(typeof(TrustFile)),File=path};
        var guid=new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
        var d=new TrustData{Size=(uint)Marshal.SizeOf(typeof(TrustData)),UI=2,Choice=1,Options=0x1000,Action=1};
        d.Info=Marshal.AllocHGlobal((int)file.Size);
        try{
            Marshal.StructureToPtr(file,d.Info,false);
            try{return WinVerifyTrust(new IntPtr(-1),ref guid,ref d)==0;}
            finally{d.Action=2;WinVerifyTrust(new IntPtr(-1),ref guid,ref d);Marshal.DestroyStructure(d.Info,typeof(TrustFile));}
        }finally{Marshal.FreeHGlobal(d.Info);}
    }
    internal static bool Verify(string file,string version){
        try{
            if((file!=Config.Ui&&file!=Config.AgentFile)||!version.StartsWith("5.1.")||!InstallEvidence.PlainFile(file))return false;
            using(var handle=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.Read)){
                var meta=FileVersionInfo.GetVersionInfo(file);
                if(meta.ProductName!="Cisco Secure Client"||!String.Equals(meta.OriginalFilename,Path.GetFileName(file),StringComparison.OrdinalIgnoreCase)
                    ||Config.VersionOf(file)!=version||!Trusted(file))return false;
                using(var cert=new X509Certificate2(X509Certificate.CreateFromSignedFile(file)))
                    return cert.GetNameInfo(X509NameType.SimpleName,false)==InstallEvidence.Vendor;
            }
        }catch{return false;}
    }
}
}
