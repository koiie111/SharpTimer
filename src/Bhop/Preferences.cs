using System.Text.Json;

namespace SharpTimer.Bhop;

public sealed record BhopPreferences(int Style=0,bool HideTimerHud=false,bool HideKeys=true,bool HidePlayers=false,int Version=1,string Size="normal",bool Speed=true,bool Records=true)
{
    public void Validate(){if(Version!=1||Style is not (0 or 2 or 9)||Size is not ("small" or "normal" or "large"))throw new ArgumentException("preferences_style_or_version_rejected");}
}
public sealed partial class RecordStore
{
    public async Task<BhopPreferences?> LoadPreferences(string steam)
    {
        if(steam.Length!=17||!steam.All(char.IsAsciiDigit))throw new ArgumentException("steam");
        await using var c=await Open();using var cmd=Command(c,null,"SELECT preferences FROM bhop_preferences WHERE steam_id64=@u",("@u",steam));
        var json=await cmd.ExecuteScalarAsync(cancellation);if(json==null)return null;
        var value=JsonSerializer.Deserialize<BhopPreferences>(Convert.ToString(json)!)??throw new ArgumentException("preferences_rejected");value.Validate();return value;
    }
    public async Task SavePreferences(string steam,BhopPreferences p)
    {
        p.Validate();if(steam.Length!=17||!steam.All(char.IsAsciiDigit))throw new ArgumentException("steam");
        await using var c=await Open();await Execute(c,null,"""
            INSERT INTO bhop_preferences(steam_id64,preferences,revision) VALUES(@u,@p,1)
            ON DUPLICATE KEY UPDATE preferences=VALUES(preferences),revision=revision+1
            """,("@u",steam),("@p",JsonSerializer.Serialize(p)));
    }
}
