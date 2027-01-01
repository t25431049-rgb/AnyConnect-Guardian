using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace AcRescue {
internal static class Lang {
    internal static string Folder {get{return Path.GetDirectoryName(Vault.Folder);}}
    static string Preference {get{return Path.Combine(Folder,"language.txt");}}
    internal static bool English=Load();
    internal static bool Load(){
        try{if(File.Exists(Preference))return File.ReadAllText(Preference).Trim()=="en";}
        catch(IOException){}catch(UnauthorizedAccessException){}
        return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName!="zh";
    }
    internal static string T(string zh,string en){return English?en:zh;}
    internal static void Switch(){
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Preference,English?"zh":"en",Encoding.ASCII);
        English=!English;
    }
}

internal sealed partial class Dashboard {
    internal static int ActivePage;
    static bool paused,allowBattery;
    internal Button language;
    Button pause,automatic;
    Label guard;
    CheckBox battery;
    Timer poll;
    NotifyIcon tray;
    ToolStripMenuItem trayPause,trayBattery;
    ContextMenuStrip backupMenu;
    string connectionLog=Path.Combine(Lang.Folder,"Connection.log");
    bool held,seen,closing;
    int misses;
    string last;
    const uint Continuous=0x80000000;
    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
    internal static bool Want(bool connected,bool plugged,bool useBattery,bool stopped){
        return connected&&(plugged||useBattery)&&!stopped;
    }
    static bool HasAddress(){
        return NetworkInterface.GetAllNetworkInterfaces().Any(n=>
            n.OperationalStatus==OperationalStatus.Up &&
            n.Description.IndexOf("Cisco AnyConnect Virtual Miniport",StringComparison.OrdinalIgnoreCase)>=0 &&
            n.Description.IndexOf("Filter-",StringComparison.OrdinalIgnoreCase)<0 &&
            n.GetIPProperties().UnicastAddresses.Any(a=>!a.Address.IsIPv6LinkLocal && !a.Address.ToString().StartsWith("169.254.") && !System.Net.IPAddress.IsLoopback(a.Address)));
    }
    void SetupControls(Panel header,bool run){
        language=ActionButton(header,Lang.T("English","简体中文"),718,18,112,40,Color.FromArgb(40,73,100),White,(o,e)=>{
            if(busy)return;
            Lang.Switch();App.RestartLanguage=true;Close();
        });
        var strip=Block(this,20,190,948,50,White);
        guard=Caption(strip,Lang.T("等待网卡状态","Waiting for adapter"),16,5,232,40,14,Teal,true);
        pause=ActionButton(strip,Lang.T("暂停防睡眠","Pause"),250,7,111,36,Paper,Ink,(o,e)=>TogglePause());
        battery=At(strip,new CheckBox{Text=Lang.T("电池供电时也防睡眠","On battery too"),ForeColor=Ink,Font=Face(14),Checked=allowBattery},378,5,165,40);
        battery.CheckedChanged+=(o,e)=>{allowBattery=battery.Checked;if(run)Tick();};
        ActionButton(strip,Lang.T("打开 Cisco","Open Cisco"),545,7,118,36,Paper,Ink,OpenCisco);
        ActionButton(strip,Lang.T("连接记录","Local log"),672,7,103,36,Paper,Ink,(o,e)=>OpenLog(connectionLog));
        automatic=ActionButton(strip,Lang.T("自动备份  ▾","Auto backup  ▾"),784,7,148,36,Color.FromArgb(224,244,241),Teal,(o,e)=>ShowBackupMenu());
        if(!run){guard.Text=Lang.T("已连接 · 防睡眠中","Connected · Staying awake");return;}
        tray=new NotifyIcon{Icon=Icon,Text=App.Name,Visible=true};
        var menu=new ContextMenuStrip();
        menu.Items.Add(Lang.T("显示主窗口","Show dashboard"),null,ShowDashboard);
        menu.Items.Add(Lang.T("打开 Cisco 客户端","Open Cisco client"),null,OpenCisco);
        menu.Items.Add(new ToolStripSeparator());
        trayPause=new ToolStripMenuItem(Lang.T("暂停防睡眠","Pause stay-awake mode"),null,(o,e)=>TogglePause());
        trayBattery=new ToolStripMenuItem(battery.Text,null,(o,e)=>battery.Checked=!battery.Checked);
        menu.Items.Add(trayPause);menu.Items.Add(trayBattery);
        menu.Items.Add(Lang.T("查看连接记录","View connection log"),null,(o,e)=>OpenLog(connectionLog));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Lang.T("退出并释放电源请求","Exit and release power request"),null,(o,e)=>Close());
        tray.ContextMenuStrip=menu;tray.DoubleClick+=ShowDashboard;tray.BalloonTipClicked+=OpenCisco;
        Resize+=(o,e)=>{if(!closing&&WindowState==FormWindowState.Minimized)Hide();};
        FormClosed+=(o,e)=>{
            closing=true;poll.Stop();poll.Dispose();
            if(held)SetThreadExecutionState(Continuous);
            tray.Visible=false;tray.Dispose();menu.Dispose();
            if(backupMenu!=null)backupMenu.Dispose();
        };
        poll=new Timer{Interval=5000};poll.Tick+=(o,e)=>Tick();poll.Start();Tick();
    }
    void ShowDashboard(object sender,EventArgs e){
        Show();WindowState=FormWindowState.Normal;Activate();
        if(!busy)scan.PerformClick();
    }
    void TogglePause(){paused=!paused;if(tray!=null)Tick();}
    void Tick(){
        bool online=false,known=true;
        try{online=HasAddress();}catch{known=false;}
        bool want=Want(online,SystemInformation.PowerStatus.PowerLineStatus==PowerLineStatus.Online,allowBattery,paused);
        if(want!=held && SetThreadExecutionState(Continuous|(want?1u:0u))!=0)held=want;
        var label=held!=want?Lang.T("电源请求失败","Power request failed"):
            !known?Lang.T("网卡状态未知","Unknown adapter state"):
            paused?Lang.T("防睡眠已暂停","Stay awake paused"):
            !online?Lang.T("等待 VPN 连接","Waiting for VPN"):
            held?Lang.T("已连接 · 防睡眠中","Connected · Staying awake"):
            Lang.T("已连接 · 电池节能中","Connected · On battery");
        pause.Text=paused?Lang.T("恢复防睡眠","Resume"):Lang.T("暂停防睡眠","Pause");
        trayBattery.Checked=allowBattery;trayPause.Checked=paused;
        guard.Text=label;guard.ForeColor=held==want?Teal:Amber;
        string status=label+" ["+(known?(online?"up":"down"):"?")+"]";
        if(status!=last){
            tray.Text=App.Name+" | "+label;
            try{
                Directory.CreateDirectory(Lang.Folder);
                File.AppendAllText(connectionLog,DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+"  "+status+Environment.NewLine,new UTF8Encoding(true));
            }catch(IOException){}catch(UnauthorizedAccessException){}
            if(last!=null && !busy && d!=null && d.State.Address!=online)scan.PerformClick();
            last=status;
        }
        if(online){seen=true;misses=0;}
        else if(!known)misses=0;
        else if(seen&&++misses>=3){
            seen=false;tray.ShowBalloonTip(6000,App.Name,Lang.T("Cisco 网卡已离线，点击检查客户端。","Cisco adapter is offline. Click to open the client."),ToolTipIcon.Warning);
        }
    }
    void OpenCisco(object sender,EventArgs e){
        if(Config.Admin){MessageBox.Show(Lang.T("请在普通用户权限下打开 Cisco。","Open Cisco as a standard user."),App.Name);return;}
        if(!File.Exists(Config.Ui)){MessageBox.Show(Lang.T("未找到客户端。请使用开始菜单。","Client not found. Try the Start menu."),App.Name);return;}
        Process.Start(new ProcessStartInfo(Config.Ui){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(Config.Ui)});
    }
    void OpenLog(string path){
        if(!File.Exists(path)){MessageBox.Show(Lang.T("暂时没有记录。","No entries yet."),App.Name);return;}
        Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"notepad.exe"),"\""+path+"\""){UseShellExecute=false});
    }
    const string JobName="CampusVPNRescue - Back up after Cisco VPN connection";
    internal static string TaskState(){
        try{
            dynamic service=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
            service.Connect();
            dynamic task=service.GetFolder(@"\").GetTask(JobName);
            if(!task.Enabled)return Lang.T("任务已停用","Task disabled");
            dynamic action=task.Definition.Actions.Item(1);
            string args=action.Arguments;
            int pos=args.IndexOf("-File ",StringComparison.OrdinalIgnoreCase);
            string script=pos<0?"":args.Substring(pos+6).Trim().Trim('"');
            if(!File.Exists(script)||!String.Equals(Path.GetFileName(script),"EventBackup.ps1",StringComparison.OrdinalIgnoreCase))
                return Lang.T("请核查任务路径","Check task path");
            return Lang.T("已启用 · 事件 2039","Enabled · Event 2039");
        }catch(COMException ex){return ex.ErrorCode==unchecked((int)0x80070002)?Lang.T("未配置","Not configured"):Lang.T("无法读取任务","Unable to read task");}
        catch{return Lang.T("状态未知","Status unavailable");}
    }
    void ShowBackupMenu(){
        if(backupMenu!=null)backupMenu.Dispose();
        var m=backupMenu=new ContextMenuStrip();
        m.Items.Add(TaskState()).Enabled=false;
        m.Items.Add(Lang.T("每个新版本首次正常连接后保存一次","Save once after a new version connects")).Enabled=false;
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add(Lang.T("查看备份记录","View backup log"),null,(o,e)=>OpenLog(Path.Combine(Lang.Folder,"连接事件备份记录.txt")));
        m.Items.Add(Lang.T("查看备份文件夹","Open backup folder"),null,Folder);
        m.Items.Add(Lang.T("打开备份脚本目录","Open setup folder"),null,(o,e)=>{
            var dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"backup");
            if(Directory.Exists(dir))Process.Start(new ProcessStartInfo(dir){UseShellExecute=true});
            else MessageBox.Show(Lang.T("请完整解压发布包。","Extract the complete release ZIP."),App.Name);
        });
        m.Items.Add(Lang.T("启用说明与任务管理","Setup and task management"),null,(o,e)=>{
            string text=Lang.T("若已启用，无需重复安装。首次配置时请核对 backup 目录的脚本，再在 Windows PowerShell 运行 RegisterEvent.ps1。请勿移动任务引用的脚本。\r\n\r\n在任务计划程序库中可核查或停用以下任务。","If already enabled, keep the existing task. For a new setup, review the backup scripts and run RegisterEvent.ps1 with Windows PowerShell. Keep the scripts in place.\r\n\r\nReview or disable this task in Task Scheduler Library.");
            if(MessageBox.Show(text+"\r\n"+JobName+"\r\n\r\n"+Lang.T("打开任务计划程序？","Open Task Scheduler?"),App.Name,MessageBoxButtons.YesNo)==DialogResult.Yes)
                Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"taskschd.msc")){UseShellExecute=true});
        });
        m.Show(automatic,0,automatic.Height);
    }
}
}
