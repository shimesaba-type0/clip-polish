namespace ClipPolish.Core;

public static class Ago
{
    public static string Of(DateTimeOffset at, DateTimeOffset now)
    {
        var minutes = (int)Math.Floor((now - at).TotalMinutes);
        return minutes switch
        {
            < 1 => "たった今",
            < 60 => $"{minutes}分前",
            < 1440 => $"{minutes / 60}時間前",
            _ => $"{minutes / 1440}日前",
        };
    }
}
