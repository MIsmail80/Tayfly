namespace Tayfly;

/// <summary>What the About page shows. Empty values are left out.</summary>
public static class AppInfo
{
    public const string Name = "Tayfly";
    public const string Author = "Mohamed Ismail";
    public const string Repository = "https://github.com/MIsmail80/Tayfly";
    public const string License = "MIT";

    public static string Version =>
        typeof(AppInfo).Assembly.GetName().Version?.ToString(3) ?? "";
}
