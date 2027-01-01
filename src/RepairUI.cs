using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.ServiceProcess;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
namespace AcRescue {
internal static class RepairActions {
    internal static async Task Elevate(string args){
        var options=new ProcessStartInfo(Application.ExecutablePath,args){
            Verb="runas",UseShellExecute=true,WorkingDirectory=Environment.SystemDirectory
        };
        using(var child=Process.Start(options)){await Task.Run(()=>child.WaitForExit());}
    }
    internal static int StartAgent(string digest){
#if TEST
        throw new InvalidOperationException("No service operations in tests.");
#else
        Config.Need(Config.Admin,Lang.T("需要同一账户的管理员授权。","Elevate with the same Windows account."));
        using(var gate=new Mutex(false,@"Local\CampusVPNRescue.2")){
            try{Config.Need(gate.WaitOne(0),Lang.T("其他修复正在进行。","Another repair is in progress."));}catch(AbandonedMutexException){}
            try{
                DeepScan.Run().CheckStart(digest);
                string question=Lang.T("启动已注册的 Cisco VPN Agent 服务？\r\n\r\n这会启动系统服务，客户端可能按现有策略重新连接。不会更改启动方式、驱动或权限。","Start the registered Cisco VPN Agent service?\r\n\r\nThe client may reconnect under its existing policy. Startup settings, drivers and permissions stay unchanged.");
                if(MessageBox.Show(question,App.Name,MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return 2;
                DeepScan.Run().CheckStart(digest);
                using(var sc=new ServiceController("csc_vpnagent")){
                    Config.Need(sc.Status==ServiceControllerStatus.Stopped,Lang.T("服务状态已变化。","Service state has changed."));
                    sc.Start();sc.WaitForStatus(ServiceControllerStatus.Running,TimeSpan.FromSeconds(15));
                    sc.Refresh();Config.Need(sc.Status==ServiceControllerStatus.Running,Lang.T("服务尚未就绪。","The service is not ready."));
                }
                MessageBox.Show(Lang.T("VPN Agent 已启动。请在 Cisco 中验证连接。","VPN Agent is running. Check the connection in Cisco."),App.Name);
                return 0;
            }finally{gate.ReleaseMutex();}
        }
#endif
    }
}
internal enum NextAction { None, Again, Quick, Smart, Start }
internal sealed class RepairDialog:Surface {
    internal NextAction Next;
    internal Button start,smart;
    readonly DeepScan checks;
    internal RepairDialog(DeepScan results):base(Lang.T("深度修复","Deep repair"),864,665){
        checks=results;
        StartPosition=FormStartPosition.CenterParent;
        var header=Block(this,0,0,864,79,Dark);
        Caption(header,Lang.T("深度修复","Deep repair"),24,10,520,34,23,White,true);
        Caption(header,Lang.T("检查本机安装与系统组件，选择合适的修复方式。","Check the local installation and system components before choosing a repair."),25,43,690,25,13,Color.FromArgb(187,211,224));
        ActionButton(header,Lang.T("导出检查结果","Export checks"),698,19,143,38,Color.FromArgb(40,73,100),White,SaveReport);
        var list=Block(this,20,95,824,322,White);
        int y=0;
        foreach(var r in results.Rows()){
            if(y>0)Block(list,16,y,792,1,Paper);
            Caption(list,r.Title,16,y+1,176,44,14,Ink,true);
            var chip=Block(list,198,y+10,73,26,r.OK?Color.FromArgb(224,244,241):Color.FromArgb(255,244,227));
            var status=Caption(chip,r.OK?Lang.T("正常","OK"):Lang.T("核查","Review"),0,0,73,26,13,r.OK?Teal:Amber,true);
            status.TextAlign=ContentAlignment.MiddleCenter;
            Caption(list,r.Detail,292,y+1,519,44,14,Slate);
            y+=46;
        }
        var note=Block(this,20,429,824,104,Color.FromArgb(231,241,248));
        Caption(note,results.Advice,16,3,794,50,15,Dark,true);
        Caption(note,results.Maintenance,16,54,794,43,13,Slate);
        ActionButton(this,Lang.T("一键恢复","One-click restore"),20,546,171,42,Teal,White,(o,e)=>SelectAction(NextAction.Quick));
        smart=ActionButton(this,Lang.T("无备份智能修复","Smart repair"),202,546,167,42,White,Teal,(o,e)=>SelectAction(NextAction.Smart));
        start=ActionButton(this,Lang.T("启动 VPN Agent","Start VPN Agent"),380,546,174,42,White,Teal,(o,e)=>SelectAction(NextAction.Start));
        start.Enabled=results.CanStart;
        ActionButton(this,Lang.T("打开 Windows 程序和功能","Open Programs and Features"),565,546,279,42,White,Ink,OpenPrograms);
        Caption(this,Lang.T("打开系统维护页不会自动卸载或重装。","Opening Windows settings does not change the installation."),21,601,495,45,13,Slate);
        ActionButton(this,Lang.T("重新检查","Rescan"),542,603,147,39,White,Ink,(o,e)=>SelectAction(NextAction.Again));
        CancelButton=ActionButton(this,Lang.T("关闭","Close"),700,603,144,39,White,Ink,(o,e)=>Close());
    }
    void SelectAction(NextAction action){Next=action;Close();}
    void OpenPrograms(object sender,EventArgs args){
        try{
            if(Config.Admin){MessageBox.Show(Lang.T("请用普通权限重新打开本工具。","Reopen Guardian as a standard user."),App.Name);return;}
            var system=Environment.SystemDirectory;
            Process.Start(new ProcessStartInfo(Path.Combine(system,"control.exe"),"appwiz.cpl"){UseShellExecute=false,WorkingDirectory=system});
        }catch(Exception ex){App.Error(ex);}
    }
    void SaveReport(object sender,EventArgs args){
        using(var dlg=new SaveFileDialog{Filter=Lang.T("文本报告 (*.txt)|*.txt","Text report (*.txt)|*.txt"),FileName="Guardian-checks-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".txt"}){
            if(dlg.ShowDialog(this)==DialogResult.OK)File.WriteAllText(dlg.FileName,checks.Report(),new UTF8Encoding(true));
        }
    }
}
internal sealed partial class Dashboard {
    internal Button quick,smart,deep;
    void SetupRepairs(Panel footer){
        quick=ActionButton(footer,Lang.T("一键恢复","One-click restore"),446,58,158,38,Teal,White,async(o,e)=>await RunRepair(NextAction.Quick));
        smart=ActionButton(footer,Lang.T("无备份智能修复","Smart repair"),614,58,166,38,Color.FromArgb(224,244,241),Teal,async(o,e)=>await RunRepair(NextAction.Smart));
        deep=ActionButton(footer,Lang.T("深度修复","Deep repair"),790,58,142,38,Paper,Ink,async(o,e)=>await RunRepair(NextAction.Again));
    }
    async Task RunRepair(NextAction action){
        if(busy)return;
        Busy(true);
        try{await ReviewRepair(action);}
        catch(Win32Exception ex){if(ex.NativeErrorCode!=1223&&!IsDisposed)App.Error(ex);}
        catch(Exception ex){if(!IsDisposed)App.Error(ex);}
        if(!IsDisposed)await Scan();
    }
    async Task ReviewRepair(NextAction action){
            while(action==NextAction.Again){
                stamp.Text=Lang.T("检查安装…","Inspecting…");
                var checks=await Task.Run(()=>DeepScan.Run());
                if(IsDisposed)return;
                UseWaitCursor=false;
                using(var dialog=new RepairDialog(checks)){
                    dialog.ShowDialog(this);
                    action=dialog.Next;
                }
                if(action==NextAction.Start){
                    string digest=checks.StartFingerprint();
                    if(Config.Admin)RepairActions.StartAgent(digest);else await RepairActions.Elevate("--start-agent "+digest);
                    action=NextAction.Again;
                }
            }
            if(IsDisposed||action==NextAction.None)return;
            UseWaitCursor=true;stamp.Text=Lang.T("正在核查…","Checking…");
            RepairMode kind=action==NextAction.Quick?RepairMode.Quick:RepairMode.Smart;
            var proposal=await Task.Run(()=>Recovery.Prepare(kind,null));
            if(IsDisposed)return;
            UseWaitCursor=false;
            if(proposal.Gate!=""){MessageBox.Show(this,proposal.Gate,Recovery.Title(kind),MessageBoxButtons.OK,MessageBoxIcon.Information);return;}
            int mask=proposal.Eligible;
            string fingerprint=proposal.Fingerprint(mask);
            if(Config.Admin)App.Confirm(null,mask,fingerprint,kind);
            else await RepairActions.Elevate((kind==RepairMode.Quick?"--quick ":"--smart ")+mask+" "+fingerprint);
    }
}
}
