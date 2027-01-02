using System;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
using System.Linq;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.ComponentModel;
using System.Reflection;
[assembly: AssemblyTitle("AnyConnect Guardian")]
[assembly: AssemblyProduct("AnyConnect Guardian")]
[assembly: AssemblyDescription("Independent Windows utility for Cisco AnyConnect and Secure Client 5.1. Prevent idle sleep, diagnose connections and back up selected registry settings.")]
[assembly: AssemblyFileVersion("3.1.0.0")]
[assembly: AssemblyVersion("3.1.0.0")]
namespace AcRescue {
internal static class App {
    internal static string Name {get{return Lang.T("AnyConnect 守护者","AnyConnect Guardian");}}
    internal static readonly Version Version=typeof(App).Assembly.GetName().Version;
    internal static bool RestartLanguage;
    internal const string TestURL="http://www.msftconnecttest.com/connecttest.txt";
    internal static void Error(Exception ex){MessageBox.Show(ex.Message,Name,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    internal static int Confirm(string id,int mask,string digest,RepairMode mode=RepairMode.Selected){
        Config.Need(Config.Admin,Lang.T("未取得管理员权限。未执行恢复。","Administrator rights were not granted. Nothing was restored."));
        using(var gate=new Mutex(false,@"Local\CampusVPNRescue.2")){
            try{Config.Need(gate.WaitOne(0),Lang.T("已有恢复窗口，请勿重复操作。","Another restore is already in progress."));}catch(AbandonedMutexException){}
            try{
                var p=Recovery.Prepare(mode,id); p.Check(mask,digest);
                if(MessageBox.Show(p.Details(mask),Lang.T("管理员确认  ·  写回 ","Administrator confirmation • Restore ")+Plan.Number(mask)+Lang.T(" 项"," values"),MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return 2;
                p=Recovery.Prepare(mode,id);
                var before=p.Apply(mask,digest);
                MessageBox.Show(Lang.T("已写入 ","Verified ")+Plan.Number(mask)+Lang.T(" 项并通过回读。\r\n操作前快照 "," restored values.\r\nPre-restore snapshot ")+before.Created.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss")+
                    Lang.T("\r\n\r\n请重新打开 Cisco 测试连接。若服务尚未运行，可在保存工作后重启电脑。","\r\n\r\nOpen Cisco to test the connection. If the service is still stopped, save your work and restart Windows."),Name,MessageBoxButtons.OK,MessageBoxIcon.Information);
                return 0;
            }finally{gate.ReleaseMutex();}
        }
    }
    [STAThread] static int Main(string[] args){
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        Application.ThreadException+=(o,e)=>Error(e.Exception);
        try{
            bool fromLogin=args.Length==1 && args[0]==StartupShortcut.Argument;
            if(args.Length==0||fromLogin){bool first;
                using(var instance=new Mutex(false,@"Local\CampusVPNToolkit.UI",out first)){
                    if(!first){
                        if(!fromLogin)WindowActivation.Request();
                        return 0;
                    }
                    using(var activate=new EventWaitHandle(false,EventResetMode.AutoReset,WindowActivation.Name)){
                        // Never create a startup entry here. Backup task migration is independent.
                        BackupTask.OnLaunch();
                        do{
                            RestartLanguage=false;
                            using(var form=new Dashboard(true,fromLogin,null,activate))Application.Run(form);
                            fromLogin=false; // Switching languages keeps an open window visible.
                        }while(RestartLanguage);
                    }
                }
                return 0;}
            if(args.Length==4&&args[0]=="--restore")return Confirm(args[1],Int32.Parse(args[2]),args[3]);
            if(args.Length==3&&(args[0]=="--quick"||args[0]=="--smart"))
                return Confirm(null,Int32.Parse(args[1]),args[2],args[0]=="--quick"?RepairMode.Quick:RepairMode.Smart);
            if(args.Length==2&&args[0]=="--start-agent")return RepairActions.StartAgent(args[1]);
            return 3;
        }catch(Exception ex){Error(ex);return 1;}
    }
}
internal class Surface : Form {
    internal static Color Ink=Color.FromArgb(20,42,66),Slate=Color.FromArgb(82,104,126),Teal=Color.FromArgb(0,112,107),Dark=Color.FromArgb(17,41,66),Paper=Color.FromArgb(241,245,249),Amber=Color.FromArgb(152,75,12),White=Color.White;
    internal float ScaleUI;
    internal int U(float size){return (int)Math.Round(size*ScaleUI);}
    internal Font Face(float size,bool bold=false){return new Font("Microsoft YaHei UI",size*ScaleUI,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);}
    internal T At<T>(Control parent,T ctrl,int x,int y,int w,int h) where T:Control {
        ctrl.SetBounds(U(x),U(y),U(w),U(h));parent.Controls.Add(ctrl);return ctrl;
    }
    internal Panel Block(Control parent,int x,int y,int w,int h,Color color){return At(parent,new Panel{BackColor=color},x,y,w,h);}
    internal Label Caption(Control parent,string text,int x,int y,int w,int h,float size,Color c,bool bold=false){
        return At(parent,new Label{Text=text,Font=Face(size,bold),ForeColor=c,TextAlign=ContentAlignment.MiddleLeft,UseMnemonic=false,AutoEllipsis=true},x,y,w,h);
    }
    internal Button ActionButton(Control parent,string text,int x,int y,int w,int h,Color bg,Color fg,EventHandler onClick){
        var b=At(parent,new Button{Text=text,UseMnemonic=false,FlatStyle=FlatStyle.Flat,Font=Face(14,true),ForeColor=fg,BackColor=bg,Cursor=Cursors.Hand,UseVisualStyleBackColor=false},x,y,w,h);
        b.FlatAppearance.BorderSize=0;b.Click+=onClick;return b;
    }
    internal TextBox Document(Control p,int x,int y,int w,int h){
        return At(p,new TextBox{BorderStyle=BorderStyle.None,Font=Face(14),BackColor=White,ForeColor=Ink,Multiline=true,WordWrap=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,TabStop=true},x,y,w,h);
    }
    internal Surface(string title,int width,int height){
        var area=Screen.PrimaryScreen.WorkingArea;
        using(var g=Graphics.FromHwnd(IntPtr.Zero))ScaleUI=Math.Max(.85f,Math.Min(g.DpiX/96f,Math.Min((area.Width-42f)/width,(area.Height-74f)/height)));
        Text=title;AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;
        StartPosition=FormStartPosition.CenterScreen;BackColor=Paper;ForeColor=Ink;Font=Face(14);AutoScroll=true;
        ClientSize=new Size(Math.Min(U(width),area.Width-30),Math.Min(U(height),area.Height-55));
        AutoScrollMinSize=new Size(U(width),U(height));
        try{Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);}catch{}
    }
}
internal sealed class Picker:Surface {
    internal int Mask;
    internal CheckedListBox choices;
    internal TextBox detail;
    internal Picker(Plan plan):base(Lang.T("预览恢复  ·  仅修改勾选的项目","Review changes • Only checked items will be restored"),780,510){
        StartPosition=FormStartPosition.CenterParent;
        Caption(this,plan.Target.ToString(),24,12,730,32,18,Ink,true);
        Caption(this,Lang.T("先确认差异。系统授权后还会再次核对备份与本机状态。","Review each change. Your system and backup will be checked again after elevation."),24,44,730,26,14,Slate);
        choices=At(this,new CheckedListBox{Font=Face(15),BorderStyle=BorderStyle.None,BackColor=White,ForeColor=Ink,CheckOnClick=true,IntegralHeight=false,HorizontalScrollbar=true},24,80,732,172);
        var slots=Enumerable.Range(0,Config.Count).Where(i=>Plan.Includes(plan.Eligible,i)).ToArray();
        foreach(int i in slots)choices.Items.Add(plan.Describe(i),true);
        detail=Document(this,24,264,732,168);
        var apply=ActionButton(this,Lang.T("继续并核对权限","Continue"),570,450,186,42,Teal,White,(o,e)=>{if(Mask!=0)DialogResult=DialogResult.OK;});
        var cancel=ActionButton(this,Lang.T("取消","Cancel"),445,450,112,42,White,Ink,(o,e)=>DialogResult=DialogResult.Cancel);CancelButton=cancel;
        Action refresh=delegate{
            Mask=0;
            foreach(int j in choices.CheckedIndices)Mask|=1<<slots[j];
            apply.Enabled=Mask!=0;
            detail.Text=Mask==0?Lang.T("未选择任何更改。","No changes selected."):plan.Details(Mask);
            detail.Select(0,0);detail.ScrollToCaret();
        };
        choices.ItemCheck+=(o,e)=>BeginInvoke(refresh);refresh();
    }
}
internal sealed partial class Dashboard:Surface {
    Label[] metrics=new Label[3]; Panel[] bars=new Panel[3],pages=new Panel[5];
    Button[] tabs=new Button[5];
    Label stamp,headline,foot,entry,more;
    Button scan,save,restore,export;
    ComboBox box;
    TextBox history,help;
    Label[] values=new Label[8]; Label tip,warning;
    ListView table;
    Diagnosis d;Plan plan;bool busy;
    internal Dashboard(bool autoScan=true,bool fromLogin=false,WindowOptions options=null,EventWaitHandle activate=null):base(App.Name,988,760){
        windowOptions=options??(autoScan?WindowOptions.Current():new WindowOptions(null,null));
        var header=Block(this,0,0,988,76,Dark);
        At(header,new PictureBox{Image=Icon.ToBitmap(),SizeMode=PictureBoxSizeMode.Zoom},23,16,44,44);
        Caption(header,App.Name,82,9,460,34,23,White,true);
        Caption(header,Lang.T("AnyConnect Guardian "+App.Version.ToString(3)+"   ·   Cisco Secure Client 5.1","v"+App.Version.ToString(3)+"   ·   Cisco Secure Client 5.1   ·   Local diagnostics"),83,42,460,23,13,Color.FromArgb(181,208,221));
        stamp=Caption(header,Lang.T("准备检查","Preparing"),562,18,144,40,14,White);
        stamp.TextAlign=ContentAlignment.MiddleRight;
        scan=ActionButton(header,Lang.T("重新自检","Run checks"),842,18,124,40,Color.FromArgb(40,73,100),White,async(o,e)=>await Scan());
        string[] names={Lang.T("注册表核对","Registry"),Lang.T("VPN Agent 服务","VPN Agent"),Lang.T("Cisco 虚拟网卡","Cisco adapter")};
        for(int i=0;i<3;i++){
            var q=Block(this,20+320*i,92,308,86,White);
            bars[i]=Block(q,0,0,4,86,Slate);
            Caption(q,names[i],19,10,275,24,14,Slate);
            metrics[i]=Caption(q,Lang.T("读取中…","Reading…"),18,34,284,42,21,Ink,true);
        }
        SetupControls(header,autoScan);
        var report=Block(this,20,252,948,380,White);
        string[] titles={Lang.T("自检概览","Overview"),Lang.T("注册表明细","Registry"),Lang.T("网络事件","Events"),Lang.T("使用说明","Guide"),WindowOptions.Title};
        for(int i=0;i<tabs.Length;i++){
            int n=i;
            tabs[i]=ActionButton(report,titles[i],10+113*i,10,i==OptionsPage?169:110,36,White,Slate,(o,e)=>SelectTab(n));
            pages[i]=Block(report,0,56,948,324,White);
        }
        SetupWindowOptions(pages[OptionsPage],fromLogin,activate);
        Block(report,0,55,948,1,Paper);
        ActionButton(report,Lang.T("打开联网检测页","Test connection"),663,10,154,36,Color.FromArgb(224,244,241),Teal,Network);
        export=ActionButton(report,Lang.T("导出报告","Export"),827,10,106,36,Paper,Ink,Export);
        headline=Caption(pages[0],Lang.T("正在核对注册表、程序文件与本地日志…","Checking registry values, program files and local events…"),19,8,910,36,17,Teal,true);
        var home=pages[0];
        string[] left={Lang.T("程序版本","Versions"),Lang.T("驱动状态","Drivers"),Lang.T("本地配置","Profiles"),Lang.T("系统代理","Proxy")},right={Lang.T("运营商提示","ISP alerts"),Lang.T("门户检测","Portal"),Lang.T("最近连接","Connected"),Lang.T("日志范围","Log scope")};
        Caption(home,Lang.T("安装与网络","Installation and network"),20,52,406,26,15,Ink,true);
        Caption(home,Lang.T("最近的 Cisco 记录","Recent Cisco events"),516,52,402,26,15,Ink,true);
        Block(home,490,57,1,144,Paper);
        for(int i=0;i<4;i++){
            int y=82+i*31;
            Caption(home,left[i],20,y,78,28,14,Slate);
            values[i]=Caption(home,"",103,y,384,28,14,Ink);
            Caption(home,right[i],516,y,100,28,14,Slate);
            values[i+4]=Caption(home,"",624,y,308,28,14,Ink);
        }
        var note=Block(home,19,219,910,89,Color.FromArgb(239,247,250));
        tip=Caption(note,"",14,6,882,29,14,Dark,true);
        warning=Caption(note,"",14,34,882,46,14,Slate);
        table=At(pages[1],new ListView{View=View.Details,FullRowSelect=true,MultiSelect=false,HideSelection=false,BorderStyle=BorderStyle.None,GridLines=false,HeaderStyle=ColumnHeaderStyle.Nonclickable,ShowItemToolTips=true,Font=Face(13)},15,9,920,247);
        string[] cols={Lang.T("项目","Item"),Lang.T("类型","Scope"),Lang.T("核对结果","Result"),Lang.T("当前值","Current"),Lang.T("参照值","Reference")};
        int[] widths={175,75,91,274,275};
        for(int i=0;i<cols.Length;i++)table.Columns.Add(cols[i],U(widths[i]));
        entry=Caption(pages[1],Lang.T("选择一行查看位置。","Select an item to see its location."),18,257,912,25,13,Ink);
        more=Caption(pages[1],"",18,282,912,29,13,Slate);
        table.SelectedIndexChanged+=(o,e)=>RowInfo();
        history=Document(pages[2],20,14,912,299);help=Document(pages[3],20,14,912,299);
        help.Text=Instructions();
        var footer=Block(this,20,643,948,107,White);
        Caption(footer,Lang.T("恢复点","Backup"),18,12,74,35,15,Ink,true);
        box=At(footer,new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Standard,Font=Face(15),DropDownWidth=U(436)},94,16,405,36);
        box.SelectedIndexChanged+=(o,e)=>{if(!busy&&d!=null)ShowResult();};
        ActionButton(footer,Lang.T("备份目录","Folder"),512,10,120,40,Paper,Ink,Folder);
        save=ActionButton(footer,Lang.T("新建备份","Save backup"),642,10,132,40,Color.FromArgb(224,244,241),Teal,SaveSnapshot);
        restore=ActionButton(footer,Lang.T("预览恢复","Preview restore"),784,10,148,40,Teal,White,Preview);
        SetupRepairs(footer);
        foot=Caption(footer,Lang.T("仅查看。没有确认不会更改注册表。","The registry stays unchanged until you confirm a restore."),18,54,416,44,13,Slate);
        SelectTab(ActivePage);Busy(true);
        if(autoScan){
            if(hideFirstShow)initialScan=async()=>await Scan();
            else Shown+=async(o,e)=>await Scan();
        }
    }
    internal void SelectTab(int n){
        ActivePage=n;

        if(n==OptionsPage)RefreshWindowOptions();
        for(int i=0;i<tabs.Length;i++){
            pages[i].Visible=i==n;
            tabs[i].BackColor=i==n?Dark:White;tabs[i].ForeColor=i==n?White:Slate;
        }
    }
    string Instructions(){
        return Lang.T("启动与托盘\r\n在“启动与托盘”中选择开机自启、自启时直接进入托盘和最小化到托盘。点击 × 时可选保留在托盘或退出程序。勾选“记住我的选择，下次不再提示”后可随时改回“每次询问”。开机自启默认关闭，只在你登录 Windows 后启动 Guardian，不会自动连接 VPN。双击托盘图标或再次打开程序显示主窗口。右键托盘图标可完全退出。\r\n\r\n","Startup & tray\r\nChoose whether Guardian runs at Windows sign-in, starts in the tray or minimizes to the tray. When closing, choose Keep in tray or Exit Guardian. You can remember your choice and reset it to Ask every time in Startup & tray. Sign-in startup is off by default and never connects the VPN. Double-click the tray icon or reopen Guardian to return. Right-click the icon to exit.\r\n\r\n")
        +Lang.T("保连\r\n最小化时仍可防止电脑空闲睡眠。退出时释放电源请求。无法阻止合盖、主动睡眠或 VPN 网关的会话超时。\r\n\r\n","Stay awake\r\nStay-awake mode continues while minimized. Exit to release the power request. This cannot prevent lid closure, explicit sleep or VPN timeouts.\r\n\r\n")
        +Lang.T("正常时\r\n确认 VPN 能访问内网资源，再点“新建备份”。程序不会自动替换现有备份。备份仅限原 Windows 账户、电脑和相同版本的四个文件使用。可在“自动备份”中检查或启用升级后首次连接备份。\r\n\r\n","Backups\r\nAfter checking access to your internal resources, click Save backup. A snapshot is tied to your PC, Windows account and matching client files. Use Auto backup to check or enable the optional Windows task. It saves one snapshot per new client version after a successful connection.\r\n\r\n")
        +Lang.T("断开时\r\n先点“重新自检”，看网络事件与注册表明细。若有门户提示，可打开联网检测页。正常返回 Microsoft Connect Test 表示该页可达，不保证 VPN 可用。切勿在 HTTP 页面输入密码。\r\n\r\n","Connection trouble\r\nRun checks and review Events. Test connection opens a Microsoft connectivity page. Microsoft Connect Test only confirms that the page is reachable. Never enter a password over HTTP.\r\n\r\n")
        +Lang.T("恢复时\r\n选择正常备份，主动断开 VPN，关闭 Cisco 窗口，等待安装或升级完成。点“预览恢复”并核对所选项，授权后再次确认。操作后请重新打开客户端验证。“操作前”只允许撤回当次涉及且符合安全限制的值，可能重新引入故障。\r\n\r\n","Restore\r\nSelect a healthy backup. Disconnect in Cisco and wait for installations to finish. Preview the changes, select values, approve elevation and confirm. Test the connection again. Undo is limited to eligible values from that operation. It can reintroduce a fault.\r\n\r\n")
        +Lang.T("保护范围\r\n可写回 5 个安装与界面值、1 个 Agent 启动方式。其他 17 项只做比对。不修复整个服务、驱动或注册表权限，不保存登录凭据，不改组织的 VPN 策略。报告仅含归类后的事件与配置摘要。\r\n\r\n","Scope\r\nFive installation and UI values and the Agent start mode can be restored. The other 17 checks are read-only. This tool cannot rebuild services, drivers or permissions. It does not store credentials or change VPN policies.\r\n\r\n")
        +Lang.T("升级 Guardian\r\n退出旧版，把新版完整解压到固定目录，按普通权限打开。新版会检查已有任务并自动更新脚本路径。在“自动备份”中确认任务已指向新版，再移除旧目录。无需重新登记，已有快照原地保留。\r\n\r\n","Updating Guardian\r\nExit the old app, extract the complete release to a permanent folder and open it as a standard user. Guardian checks the existing task and updates its script path. Check Auto backup before removing the old folder. Your snapshots stay in place.\r\n\r\n")
        +Lang.T("修复工具\r\n一键恢复会自动选择最新的兼容正常备份。智能修复无需备份，仅补回安装记录能证明的缺失值。深度修复可检查驱动、设备、服务和权限，并启动符合条件的已停止服务。请先主动断开 VPN，等更新完成。写入前会显示项目供你确认。\r\n\r\n","Repair tools\r\nOne-click restore selects the latest compatible healthy backup. Smart repair fills missing values verified by the installer without a backup. Deep repair checks drivers, devices, services and permissions and can start an eligible stopped service. Disconnect the VPN and wait for updates to finish. Review changes before approving them.\r\n\r\n")
        +Lang.T("本机备份目录\r\n","Backup folder\r\n")+Vault.Folder;
    }
    void Busy(bool state){
        language.Enabled=!state;busy=state;scan.Enabled=save.Enabled=restore.Enabled=export.Enabled=box.Enabled=!state;
        quick.Enabled=smart.Enabled=deep.Enabled=!state;
        UseWaitCursor=state;
    }
    async Task Scan(){
        Busy(true);stamp.Text=Lang.T("正在自检…","Checking…");
        try{var result=await Task.Run(()=>Diagnosis.Scan());if(!IsDisposed)Populate(result);}
        catch(Exception ex){if(!IsDisposed){stamp.Text=Lang.T("检查失败","Check failed");scan.Enabled=language.Enabled=true;busy=false;UseWaitCursor=false;if(Visible)App.Error(ex);}}
    }
    internal void Populate(Diagnosis result){
        d=result;busy=true;box.Items.Clear();
        foreach(var b in d.Backups)box.Items.Add(b);
        var pick=d.Backups.FirstOrDefault(b=>!b.Undo&&b.Compatible(d.State))??d.Backups.FirstOrDefault(b=>!b.Undo)??d.Backups.FirstOrDefault();
        if(pick!=null)box.SelectedItem=pick;
        else {box.Items.Add(Lang.T("尚无备份","No backups"));box.SelectedIndex=0;}
        stamp.Text=Lang.T("检查于  ","Checked  ")+d.Time.ToString("HH:mm:ss");
        Busy(false);ShowResult();
    }
    void Metric(int i,string text,bool ok){
        metrics[i].Text=text;bars[i].BackColor=ok?Teal:Amber;
    }
    void ShowResult(){
        var s=d.State;var b=box.SelectedItem as Snapshot;
        plan=new Plan(s,b);
        bool matched=b!=null&&b.Compatible(s);
        int diff=s.Fields.Select((f,i)=>{string v=b==null?f.Expected:b.Values[i];return v!=null&&!Config.Same(s.Values[i],v);}).Count(changed=>changed);
        Metric(0,b==null?Lang.T("无备份，按预期核对","No baseline"):!matched?Lang.T("版本或文件有变化","Files changed"):diff==0?Lang.T("23 项一致","23 matched"):diff+Lang.T(" 项存在差异"," differences"),matched&&diff==0&&s.Block=="");
        Metric(1,s.AgentStatus,s.Running);Metric(2,s.AdapterText,s.Address);
        headline.Text=d.Headline(plan);
        headline.ForeColor=matched&&diff==0&&s.Running&&s.Block==""&&d.Portal<=d.Connected&&d.Alert<=d.Connected?Teal:Amber;
        values[0].Text="Agent "+(s.Version==""?Lang.T("未知","Unknown"):s.Version)+Lang.T("   /   界面 ","   /   UI ")+(s.UI==""?Lang.T("未知","Unknown"):s.UI);
        values[1].Text=s.DriverStatus;values[2].Text=d.Profile;values[3].Text=d.Proxy;
        values[4].Text=Diagnosis.When(d.Alert)+"    ·    "+d.AlertCount+Lang.T(" 条"," events");
        values[5].Text=Diagnosis.When(d.Portal)+"    ·    "+d.PortalCount+Lang.T(" 条"," events");
        values[6].Text=Diagnosis.When(d.Connected);
        values[7].Text=d.LogError!=""?Lang.T("部分日志不可读","Incomplete log"):Lang.T("读取了 ","Read ")+d.Scanned+Lang.T(" 条相关事件"," events");
        tip.Text=Lang.T("再遇到“运营商限制”时，先点右上角的“打开联网检测页”。","Seeing a service provider warning? Select Test connection above.");
        warning.Text=Lang.T("确认网络已登录后重试 Cisco。若仍失败，可换手机热点对比。网卡有地址不代表内网资源可用。\r\n门户检测可能误判。请核实认证页的域名和 HTTPS 证书，切勿在 HTTP 页面输入密码。","Confirm network sign-in, then retry Cisco. A mobile hotspot can help isolate the issue.\r\nCheck the portal domain and HTTPS certificate. Never enter a password over HTTP.");
        if(plan.Diff>0){
            tip.Text=Lang.T("先查看“注册表明细”。有差异不一定代表损坏，请核对所选恢复点。","Check the selected backup and review the Registry tab before deciding what to restore.");
            warning.Text=plan.Gate!=""?plan.Gate:Lang.T("请确认已断开 VPN 并关闭 Cisco 窗口。点“预览恢复”后可逐项选择，授权前请核对完整路径。","Disconnect first and close the Cisco window. Preview the values and their paths before approving a restore.");
        }
        if(d.Bad>0||d.VaultError!=""){
            tip.Text=d.VaultError!=""?d.VaultError:Lang.T("已忽略 ","Skipped ")+d.Bad+Lang.T(" 份不可用的备份。"," unreadable backups.");
            warning.Text=Lang.T("请核对是否使用原电脑和 Windows 账户，保持备份原文件名。不要将其他电脑的备份写回本机。","Use the same PC, Windows account and original filenames. Do not import another computer's backup.");
        }
        history.Text=d.History();history.Select(0,0);history.ScrollToCaret();
        foot.Text=b==null?Lang.T("请在 VPN 正常可用时创建第一份备份。","Create your first snapshot while the VPN is working normally."):plan.Gate==""?Lang.T("已发现可恢复差异。写入前会请求管理员确认，并保留操作前快照。","Changes found. Restore requires confirmation and saves a pre-restore snapshot."):plan.Gate;
        if(b!=null && matched && plan.Diff==0)foot.Text=Lang.T("备份已加密，写入前会再次确认。","Backups are encrypted. Changes require confirmation.");
        restore.Text=b!=null&&b.Undo?Lang.T("预览撤回","Preview undo"):Lang.T("预览恢复","Preview restore");
        table.BeginUpdate();table.Items.Clear();
        foreach(int i in Enumerable.Range(0,s.Fields.Length).OrderBy(i=>Config.Same(s.Values[i],b==null?s.Fields[i].Expected:b.Values[i])?1:0)){
            var f=s.Fields[i];string v=b==null?f.Expected:b.Values[i];bool same=Config.Same(s.Values[i],v);
            var row=new ListViewItem(new[]{f.Label,i<Config.Count?Lang.T("可恢复","Restore"):Lang.T("只读","Read only"),v==null?Lang.T("无参照","None"):same?Lang.T("一致","Match"):Lang.T("有差异","Changed"),Config.Display(s.Values[i],i,f),Config.Display(v,i,f)});
            row.ForeColor=v==null?Slate:same?Ink:Amber;
            if(!same&&v!=null)row.BackColor=Color.FromArgb(255,244,227);
            row.Tag=i;row.ToolTipText=f.Address+Lang.T("\r\n当前  ","\r\nCurrent  \u0020")+row.SubItems[3].Text+Lang.T("\r\n参照  ","\r\nReference  \u0020")+row.SubItems[4].Text;
            table.Items.Add(row);
        }
        table.EndUpdate();entry.Text=Lang.T("选择一项查看完整注册表位置。鼠标停留可查看内容。","Select a row for its full registry location. Hover to inspect both values.");
        more.Text=b==null?Lang.T("当前参照来自安装预期，尚无可恢复备份。","Comparing with installation defaults. No backup available."):Lang.T("参照值来自所选快照。只读项有变化时请先核实原因。","The selected snapshot is the reference. Check why read-only values changed before proceeding.");
    }
    void RowInfo(){
        if(table.SelectedItems.Count==0)return;
        var row=table.SelectedItems[0];int i=(int)row.Tag;
        entry.Text=d.State.Fields[i].Address;
        string why=plan.Why(i);
        more.Text=i>=Config.Count?Lang.T("只做核对，不自动修改该值。","Read only. This value cannot be changed here."):why!=""?why:Lang.T("当前  ","Current  \u0020")+row.SubItems[3].Text;
    }
    void Network(object sender,EventArgs e){
        if(Config.Admin){MessageBox.Show(Lang.T("请用普通权限启动本工具后再打开网页。","Open the app without elevation to launch a browser."),App.Name);return;}
        if(MessageBox.Show(Lang.T("将在默认浏览器打开微软联网检测页。\r\n","Open the Microsoft connectivity test in your default browser?\r\n")+App.TestURL+Lang.T("\r\n\r\n正常内容为 Microsoft Connect Test。若页面跳转，请核实域名和 HTTPS 证书，不要在 HTTP 页面输入密码。是否继续？","\r\n\r\nExpect Microsoft Connect Test. If redirected, verify the domain and HTTPS certificate. Never enter a password over HTTP."),App.Name,MessageBoxButtons.OKCancel,MessageBoxIcon.Information)==DialogResult.OK)
            Process.Start(new ProcessStartInfo(App.TestURL){UseShellExecute=true});
    }
    void Export(object sender,EventArgs e){
        using(var dlg=new SaveFileDialog{Title=Lang.T("导出本地自检摘要","Export local report"),Filter=Lang.T("文本报告 (*.txt)|*.txt","Text report (*.txt)|*.txt"),FileName=Lang.T("AnyConnect守护者-自检-","AnyConnectGuardian-report-")+d.Time.ToString("yyyyMMdd-HHmmss")+".txt"}){
            if(dlg.ShowDialog(this)==DialogResult.OK)File.WriteAllText(dlg.FileName,d.Report(plan),new UTF8Encoding(true));
        }
    }
    void Folder(object sender,EventArgs e){
        Directory.CreateDirectory(Vault.Folder);
        Process.Start(new ProcessStartInfo(Vault.Folder){UseShellExecute=true});
    }
    async void SaveSnapshot(object sender,EventArgs e){
        if(MessageBox.Show(Lang.T("请确认刚刚能够正常访问内网资源。\r\n将新增一个本机加密备份，旧备份会保留。继续吗？","Can you access your internal resources?\r\nSave a new encrypted backup? Existing files will be kept."),App.Name,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        Busy(true);
        try{
            var b=await Task.Run(()=>Vault.Manual());
            MessageBox.Show(Lang.T("备份已保存并通过回读验证。\r\n","Backup saved and verified.\r\n")+b.ToString(),App.Name);
        }catch(Exception ex){App.Error(ex);}
        if(!IsDisposed)await Scan();
    }
    async void Preview(object sender,EventArgs e){
        if(plan.Gate!=""){SelectTab(1);MessageBox.Show(plan.Gate,App.Name);return;}
        int mask;
        using(var pick=new Picker(plan)){
            if(pick.ShowDialog(this)!=DialogResult.OK)return;
            mask=pick.Mask;
        }
        Busy(true);
        try{
            string id=plan.Target.ID,digest=plan.Fingerprint(mask);
            if(Config.Admin)App.Confirm(id,mask,digest);
            else await RepairActions.Elevate("--restore "+id+" "+mask+" "+digest);
        }catch(Win32Exception ex){if(ex.NativeErrorCode!=1223)App.Error(ex);}
        catch(Exception ex){App.Error(ex);}
        if(!IsDisposed)await Scan();
    }
}
}
