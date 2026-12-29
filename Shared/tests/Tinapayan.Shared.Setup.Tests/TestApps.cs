namespace Tinapayan.Shared.Setup.Tests;

/// <summary>The apps the setup is tried on, made up: one with an API for the shop's others, one with none.</summary>
internal static class TestApps
{
    public static AppDescription WithApi { get; } = new()
    {
        Name = "TinapayanCafe",
        Accent = (32, 159, 181),
        About = "Coffee for Tinapayan Festival Bakeshoppe.",
        Exe = "TinapayanCafe.Maui.exe",
        Role = "tinapayancafe",
        Database = "tinapayan",
        Section = "cafe",
        EarlierDatabase = "tinapayancafe",
        Keeps = "menu and prices",
        MsiUpgradeCode = "{A3C1D7A0-52D5-4B7B-9D1B-0C9C0C2E7A11}",
        Service = new ApiDescription
        {
            Title = "Price API",
            Serves = "menu and prices",
            ReadBy = "TinapayanTill",
            ServiceName = "TinapayanCafePriceApi",
            Port = 5290,
            TestPort = 5297,
            Folder = "PriceApi",
            Exe = "TinapayanCafe.PriceApi.exe",
            SettingsFile = "priceapi.json",
            SettingsSection = "PriceApi",
            ReaderRole = "tinapayancafe_reader",
            Switch = "price-api",
        },
    };

    public static AppDescription Plain { get; } = WithApi with { Service = null };
}
