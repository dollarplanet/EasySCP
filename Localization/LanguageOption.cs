namespace EasySCP.Localization;

public sealed record LanguageOption(string Code, string NativeName)
{
    public override string ToString() => NativeName;
}
