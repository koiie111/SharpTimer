using SharpTimerAPI.Bhop;

namespace SharpTimer.Bhop.Panorama;

// Value-only state. No controller/pawn crosses the worker boundary.
public sealed class Presentation(Viewer viewer)
{
    public Viewer Viewer { get; } = viewer;
    public bool Menu;
    public string Tab="home", Period="7d", Status="", Summary="";
    public int Offset, Epoch, Style, Target=-1;
    public ulong TargetSteam;
    public long Course;
    public bool Loading;
    public string Leader="—", WeekLeader="—";
    public double Resend;
    public double NextRead, Redraw, ClickAfter;
    public IReadOnlyList<LeaderboardRow> Rows=[];
    public LeaderboardPage? All, Week;
    public Guid Finish;
    public double FinishUntil;
    public string FinishTime="", FinishDelta="—", FinishPlaces="—", FinishStorage="pending_local";
    public void Invalidate() { Epoch++;Loading=false;Rows=[];All=null;Week=null;NextRead=0;Summary="";Leader="—";WeekLeader="—"; }
    public void Close(){Menu=false;Invalidate();}
    public int BeginRead(){Loading=true;Rows=[];Status="Загрузка…";return ++Epoch;}
    public bool Apply(int epoch,LeaderboardPage? all,LeaderboardPage? week,string summary)
    {
        if(epoch!=Epoch)return false;
        Loading=false;All=all;Week=week;Summary=summary;
        Rows=(Period=="all"?all:week)?.Rows??[];
        Status=all==null||week==null?"Ошибка хранилища · повторите запрос":all.Stale||week.Stale?"Устаревший снимок · обновите":Rows.Count==0?"Нет результатов":"";
        return true;
    }
    public void Start(){Finish=Guid.Empty;FinishUntil=0;}
    public void Finished(Guid run,double now,string time,string delta)
    {Finish=run;FinishUntil=now+6;FinishTime=time;FinishDelta=delta;FinishPlaces="Общее: — · За 7 дней: — (ожидание)";FinishStorage="pending_local";}
    public bool UpdateFinish(Guid run,string state){if(Finish!=run)return false;FinishStorage=state;return true;}
    public static string Text(string value,int max=128) => new(value.Where(c=>!char.IsControl(c)&&c!='<'&&c!='>').Take(max).ToArray());
}
