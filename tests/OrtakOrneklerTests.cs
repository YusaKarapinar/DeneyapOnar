using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using KartOnar;
using Xunit;

/// <summary>Örnekleri PowerShell, JavaScript ve Python testleri de okur.</summary>
public class OrtakOrneklerTests
{
    private static readonly JsonNode Ornekler = JsonNode.Parse(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Sozlesme", "log-paketi.json")));

    private static string[] Metinler(string konu, string tur) =>
        Ornekler[konu][tur].AsArray().Select(x => (string)x).ToArray();

    private static JsonNode[] Uretilenler(string uretici) =>
        Ornekler["paketler"].AsArray().Where(x => (string)x["uretici"] == uretici).ToArray();

    private static byte[] Bayt(JsonNode paket) => Encoding.UTF8.GetBytes(paket.ToJsonString());

    private static void Ayni(JsonNode beklenen, byte[] json, string ad)
    {
        var gelen = JsonNode.Parse(json);
        Assert.True(JsonNode.DeepEquals(beklenen, gelen), $"{ad}\n{beklenen.ToJsonString()}\n{gelen.ToJsonString()}");
    }

    [Fact]
    public void DestekKodlari()
    {
        Assert.All(Metinler("kodlar", "gecerli"), k => Assert.True(LogGonderimi.KodGecerli(k), k));
        Assert.All(Metinler("kodlar", "gecersiz").Concat(Metinler("kodlar", "yalnizKutuDuzeltir")),
            k => Assert.False(LogGonderimi.KodGecerli(k), k));
    }

    [Fact]
    public void TunelAdresleri()
    {
        Assert.All(Metinler("tuneller", "gecerli"), a =>
        {
            Assert.True(Tunel.Gecerli(a), a);
            Assert.Equal(a, Tunel.TunelUrlAyristir($"INF | {a} |"));
        });
        Assert.All(Metinler("tuneller", "gecersiz"), a =>
        {
            Assert.False(Tunel.Gecerli(a), a);
            Assert.Throws<ArgumentException>(() => Tunel.Olustur("PC", a, "ali"));
            // Günlükte satır sonu adresin parçası değildir.
            if (!a.Any(char.IsWhiteSpace)) Assert.Null(Tunel.TunelUrlAyristir($"INF | {a} |"));
        });
    }

    [Fact]
    public void TunelKaydiOrnekleUretilir() => Assert.All(Uretilenler("Tunel.Olustur"), ornek =>
    {
        var paket = ornek["paket"];
        var bitis = (long?)paket["bitis"];
        var uretilen = Tunel.Olustur((string)paket["bilgisayar"], (string)ornek["girdi"]["adres"],
            (string)ornek["girdi"]["hesap"], new AtolyeBilgisi((int?)paket["numara"], (string)paket["kimlik"]),
            bitis == null ? null : DateTimeOffset.FromUnixTimeSeconds(bitis.Value).LocalDateTime);
        Ayni(paket, LogGonderimi.HazirlaJson(uretilen), (string)ornek["ad"]);
    });

    [Fact]
    public void GunlukPaketiOrnekleAyniYazilir() => Assert.All(Uretilenler("LogPaketi"), ornek =>
        Ayni(ornek["paket"], LogGonderimi.HazirlaJson(LogGonderimi.Oku<LogPaketi>(Bayt(ornek["paket"]))), (string)ornek["ad"]));

    [Fact]
    public void KirpmaGunlukDisindakiAlanlariKorur()
    {
        var beklenen = Uretilenler("LogPaketi").Single(x => (string)x["ad"] == "bütün alanlar dolu")["paket"].DeepClone();
        // Pakete eklenen alan örnekte de doldurulur; yoksa kırpmada kaybolduğu görülmez.
        Assert.All(typeof(LogPaketi).GetFields(), a => Assert.NotNull(beklenen[a.Name]));
        var paket = LogGonderimi.Oku<LogPaketi>(Bayt(beklenen));
        paket.log = new string('ş', LogGonderimi.Sinir) + "son";
        var json = LogGonderimi.HazirlaJson(paket);
        var log = (string)JsonNode.Parse(json)["log"];
        Assert.StartsWith("_Log başı", log);
        Assert.EndsWith("son", log);
        beklenen["log"] = log;
        Ayni(beklenen, json, "kırpılan");
    }
}
