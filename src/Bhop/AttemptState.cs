namespace SharpTimer.Bhop;

public enum AttemptMode { Ready,Running,Practice,Finished,Stopped }
public sealed class AttemptState
{
    public AttemptMode Mode {get;private set;}=AttemptMode.Ready;
    public bool Armed {get;private set;}=true;
    public string Reason {get;private set;}="new_start";
    public bool PracticeSelected {get;private set;}
    public void Practice(string reason){
        // Player-selected tools stay practice even if a later physics check changes Reason.
        PracticeSelected |= reason is "practice" or "noclip" or "checkpoint_save" or "checkpoint_load" or "teleport_end";
        Mode=AttemptMode.Practice;Armed=false;Reason=reason;
    }
    public void Restart(){PracticeSelected=false;Mode=AttemptMode.Ready;Armed=true;Reason="new_start_required";}
    // Called only for a fresh departure from the map's start zone. Never revive
    // a cancelled attempt in flight; the new attempt still passes every ranked gate.
    public void PrepareStart(){if(!PracticeSelected)Restart();}
    public bool Start(bool allowed) {
        if(!Armed||!allowed){Mode=AttemptMode.Practice;return false;}
        Mode=AttemptMode.Running;return true;
    }
    public bool Finish(){if(Mode!=AttemptMode.Running)return false;Mode=AttemptMode.Finished;return true;}
}
