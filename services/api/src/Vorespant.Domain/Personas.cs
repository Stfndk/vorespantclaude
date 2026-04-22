namespace Vorespant.Domain;

/// <summary>
/// The five store personas from the requirements. Also DRS staff roles.
/// </summary>
public static class Personas
{
    public const string Flaskedreng = "flaskedreng";
    public const string Souschef = "souschef";
    public const string Kobmand = "kobmand";
    public const string Distriktchef = "distriktchef";
    public const string Hovedkontor = "hovedkontor";

    // DRS workforce personas
    public const string DrsKs = "drs_ks";
    public const string DrsTsg = "drs_tsg";

    public static readonly IReadOnlyList<string> StorePersonas = [Flaskedreng, Souschef, Kobmand, Distriktchef, Hovedkontor];
    public static readonly IReadOnlyList<string> DrsPersonas = [DrsKs, DrsTsg];
}
