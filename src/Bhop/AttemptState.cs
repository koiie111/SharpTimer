namespace SharpTimer.Bhop;

public enum AttemptMode { Ready,Running,Practice,Finished,Stopped }
public sealed class AttemptState
{
    public AttemptMode Mode {get;private set;}=AttemptMode.Ready;
    public bool Armed {get;private set;}=true;
    public string Reason {get;private set;}="new_start";
    public void Practice(string reason){Mode=AttemptMode.Practice;Armed=false;Reason=reason;}
    public void Restart(){Mode=AttemptMode.Ready;Armed=true;Reason="new_start_required";}
    public bool Start(bool allowed) {
        if(!Armed||!allowed){Mode=AttemptMode.Practice;return false;}
        Mode=AttemptMode.Running;return true;
    }
    public bool Finish(){if(Mode!=AttemptMode.Running)return false;Mode=AttemptMode.Finished;return true;}
}
