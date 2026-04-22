using Vorespant.Dis.Application.Facades;

namespace Vorespant.Dis.Api.Stubs;

/// <summary>
/// Static canned sample data for the DIS Adapter facades. Lives in-memory.
/// Replaced by real upstream clients when DIS publishes the integration contract (GAP-005).
/// Keep the shapes close to what DRS has described so code consuming the facades
/// does not need to change significantly when real data arrives.
/// </summary>
internal static class SampleData
{
    public static readonly IReadOnlyList<Chain> Chains =
    [
        new("CHAIN-001", "Netto",                "Copenhagen", 480),
        new("CHAIN-002", "Føtex",                "Aarhus",     110),
        new("CHAIN-003", "Bilka",                "Copenhagen", 18),
        new("CHAIN-004", "Rema 1000",            "Horsens",    390),
        new("CHAIN-005", "Meny",                 "Taastrup",   127),
        new("CHAIN-006", "Coop365",              "Albertslund", 225),
        new("CHAIN-007", "Lidl",                 "Kolding",    140),
    ];

    public static readonly IReadOnlyList<Store> Stores =
    [
        new("STORE-0001", "CHAIN-001", "Netto Amager",           "København S",  "2300", "Amagerbrogade 154",  55.6582, 12.6061, "Man–Søn 07–22"),
        new("STORE-0002", "CHAIN-001", "Netto Nørrebro",         "København N",  "2200", "Nørrebrogade 120",   55.6938, 12.5577, "Man–Søn 07–22"),
        new("STORE-0003", "CHAIN-002", "Føtex Fisketorvet",      "København V",  "1561", "Kalvebod Brygge 59", 55.6614, 12.5674, "Man–Søn 08–21"),
        new("STORE-0004", "CHAIN-004", "Rema 1000 Østerbro",     "København Ø",  "2100", "Ndr. Frihavnsgade 85", 55.7022, 12.5805, "Man–Søn 07–22"),
        new("STORE-0005", "CHAIN-003", "Bilka Hundige",          "Greve",        "2670", "Hundige Centervej 48", 55.5849, 12.2961, "Man–Søn 08–22"),
        new("STORE-0006", "CHAIN-005", "Meny Valby",             "Valby",        "2500", "Valby Langgade 72",  55.6667, 12.5033, "Man–Søn 08–21"),
    ];

    public static readonly IReadOnlyList<Sku> Skus =
    [
        new("SKU-050050-A", "Plastflaske 0,5 L",  "Plast", 1.00m,  "5712345678901"),
        new("SKU-050150-A", "Plastflaske 1,5 L",  "Plast", 3.00m,  "5712345678918"),
        new("SKU-033000-A", "Dåse 0,33 L",        "Metal", 1.00m,  "5712345678925"),
        new("SKU-050000-G", "Glasflaske 0,5 L",   "Glas",  1.50m,  "5712345678932"),
    ];

    public static readonly IReadOnlyList<RvmStatus> RvmStatuses =
    [
        new("RVM-0001", "STORE-0001", "Tomra T-9", "Online",      DateTimeOffset.UtcNow.AddMinutes(-2),  1840),
        new("RVM-0002", "STORE-0001", "Tomra T-9", "Online",      DateTimeOffset.UtcNow.AddMinutes(-1),  1620),
        new("RVM-0003", "STORE-0002", "Tomra T-9", "Online",      DateTimeOffset.UtcNow.AddSeconds(-30), 2030),
        new("RVM-0004", "STORE-0003", "Tomra T-70","Alarm",       DateTimeOffset.UtcNow.AddMinutes(-12),  780),
        new("RVM-0005", "STORE-0004", "Tomra T-9", "Maintenance", DateTimeOffset.UtcNow.AddMinutes(-40),    0),
    ];

    public static readonly IReadOnlyList<RvmAlarm> Alarms =
    [
        new("ALRM-0001", "RVM-0004", "P2",  "JAM-FLAKE",      "Flaskelåger klemt i indføring",                DateTimeOffset.UtcNow.AddMinutes(-12), null),
        new("ALRM-0002", "RVM-0001", "P3",  "LEVEL-WARN",     "Mellemlager 85% fyldt",                         DateTimeOffset.UtcNow.AddMinutes(-48), null),
        new("ALRM-0003", "RVM-0005", "P2",  "TEMP-HIGH",      "Motor-temperatur over grænse — inspektion",    DateTimeOffset.UtcNow.AddHours(-2),    null),
    ];

    public static readonly IReadOnlyList<ZylincCase> OpenCases =
    [
        new("CASE-10001", "STORE-0003", "RVM-0004", "RvmFault",     "InProgress", "Flaskejam — teknik tilkaldt",  "tech+anna@drs.dk", DateTimeOffset.UtcNow.AddMinutes(-10), null),
        new("CASE-10002", "STORE-0001", null,       "General",      "Open",       "Anmodning om ekstra afhentning", null,            DateTimeOffset.UtcNow.AddHours(-3),    null),
    ];

    public static readonly IReadOnlyList<Contact> Contacts =
    [
        new("CON-0001", "Anna Hansen",      "Købmand",     "anna@netto-amager.dk",   "+4522334455", "STORE-0001", true),
        new("CON-0002", "Ole Sørensen",     "Souschef",    "ole@netto-amager.dk",    "+4533445566", "STORE-0001", true),
        new("CON-0003", "Mette Kristensen", "Distriktchef","mette.k@netto.dk",       "+4544556677", null,         true),
        new("CON-0004", "Jens Petersen",    "Flaskedreng", null,                     null,          "STORE-0001", true),
    ];
}
