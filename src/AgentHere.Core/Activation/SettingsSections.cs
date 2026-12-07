namespace AgentHere.Core.Activation;

/// <summary>Settings window tab indexes, in sidebar order.</summary>
public static class SettingsSections
{
    public const int History = 0;
    public const int Agents = 1;
    public const int Templates = 2;
    public const int Activation = 3;
    public const int InputPrompt = 4;
    public const int Terminal = 5;
    public const int Appearance = 6;
    public const int General = 7;
    public const int About = 8;

    public const int Last = About;

    public static int Clamp(int index) => Math.Clamp(index, History, Last);
}
