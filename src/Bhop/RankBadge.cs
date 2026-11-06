namespace SharpTimer.Bhop;

// Cosmetic titles for the all-time map/style placement, matching the upstream
// percentile bands. Never used by admission, result sorting or points arithmetic.
public static class RankBadge
{
    public static readonly string[] Keys=["unranked","bronze","silver","gold","platinum","diamond","master","legend","royalty","god","champion"];
    public static readonly string[] Titles=["Без звания","Бронза","Серебро","Золото","Платина","Алмаз","Мастер","Легенда","Элита","Божество","Чемпион"];
    public static int Index(long? place,long total)
    {
        if(place is not >0||total<=0||place>total)return 0;
        if(place==1)return 10;
        double percent=(double)place.Value/total*100;
        double[] bands=[100,85,70,55,40,25,10,3,1];
        for(int i=bands.Length-1;i>=0;i--)if(percent<=bands[i])return i+1;
        return 1;
    }
}
