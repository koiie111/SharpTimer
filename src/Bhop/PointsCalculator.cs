namespace SharpTimer.Bhop;

// Arithmetic from SharpTimer v0.4.2 CalculateCompletion/Tier/Top10/Groups.
// Standard mode = 1.0; rank is deterministic journal order, not finish count.
public static class PointsCalculator
{
    public const int Version = 1;
    public static long Calculate(int tier, int style, int rank, int participants)
    {
        if(tier is <1 or >8 || style is not (0 or 2 or 9) || rank<1 || rank>participants)
            throw new ArgumentException("points_dimension");
        int baseline = new[]{25,50,100,200,400,600,800,1000}[tier-1];
        double n=participants;
        double wr=Math.Max(250*tier,tier switch {
            1=>58.5+1.75*n/6,2=>82.15+2.8*n/5,3=>117+3.5*n/4,
            4=>164.25+5.74*n/4,5=>234+7*n/4,6=>328+14*n/4,
            7=>420+21*n/4,8=>560+30*n/4,_=>0});
        double extra;
        if(rank<=10)extra=wr*new[]{1.0,.8,.75,.7,.65,.6,.55,.5,.45,.4}[rank-1];
        else {
            double percentile=100.0*rank/participants;
            int group=Array.FindIndex(new[]{3.125,6.25,12.5,25,50},p=>percentile<=p);
            extra=group<0?0:wr*.25/Math.Pow(1.5,group);
        }
        return checked((long)Math.Round((baseline+extra)*(style==0?1:1.3)));
    }
}
