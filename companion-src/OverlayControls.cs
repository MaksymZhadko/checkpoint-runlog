using System;
using System.Diagnostics;
using System.Windows.Forms;

namespace CheckpointDesktop {
    public partial class ConsoleWindow {
        readonly Stopwatch previewClock=new Stopwatch();
        Button previewDesktopButton;
        const int PreviewSeconds=15;

        void AddOverlayPreviewControls(FlowLayoutPanel row) {
            previewDesktopButton=Button("Preview desktop HUD");
            previewDesktopButton.Click+=(sender,args)=>{
                if(previewClock.IsRunning){previewClock.Reset();Message("Desktop preview closed.");}
                else {previewClock.Restart();Message("Previewing the desktop HUD for 15 seconds on your selected display.");}
                UpdateHUD();
            };
            row.Controls.Add(previewDesktopButton);
            Action(row,"Open OBS preview",(sender,args)=>{
                if(String.IsNullOrEmpty(feed.Url)){Message("The local OBS source is unavailable.");return;}
                try {Process.Start(new ProcessStartInfo(feed.Url){UseShellExecute=true});}
                catch(Exception ex){Message("Open the displayed OBS URL in your browser. "+ex.Message);}
            });
        }
        CheckBox CreateKeepVisibleControl(){
            var always=Check("Keep desktop HUD visible while idle");
            always.Checked=prefs.OverlayWhileIdle;
            always.CheckedChanged+=(sender,args)=>{prefs.OverlayWhileIdle=always.Checked;Persist();UpdateHUD();};
            return always;
        }

        void PresentOverlay(HudData live) {
            // This independently owned OBS source keeps receiving real state when the desktop HUD is hidden or tested.
            feed.Update(live);
            if(previewClock.IsRunning && previewClock.Elapsed.TotalSeconds>=PreviewSeconds)previewClock.Reset();
            bool preview=previewClock.IsRunning;
            if(previewDesktopButton!=null){
                string label=preview?"Close HUD preview":"Preview desktop HUD";
                if(previewDesktopButton.Text!=label)previewDesktopButton.Text=label;
            }
            HudData display=live;
            if(preview){
                display=new HudData{game=live.game,zone=live.zone,state="Preview",elapsed=live.elapsed,running=false,
                    code=live.code,title=live.title,hint=live.hint};
                if(String.IsNullOrEmpty(display.code)){
                    display.title="Desktop HUD preview";
                    display.hint="The timer and current objective appear here while you play.";
                }
            }
            bool gameActive=active || (selected!=null && runningGame==selected.Id);
            overlay.Set(display,prefs.Corner,prefs.Monitor,preview||prefs.Overlay&&(gameActive||prefs.OverlayWhileIdle));
        }
    }
}
