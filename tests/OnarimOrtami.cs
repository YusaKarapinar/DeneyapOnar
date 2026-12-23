using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using KartOnar;

internal sealed class OnarimOrtami : ISistem, IOnarimOrtami, IKomut, IDisposable
{
    public string KorumaliKok { get; } = Directory.CreateTempSubdirectory().FullName;
    public string PayloadDizini => Path.Combine(KorumaliKok, "payload");
    public string GenelIdeDizini => Path.Combine(KorumaliKok, "Arduino IDE");
    public SinifSunucusu Sinif { get; set; } = new(_ => null);
    public SistemBilgisi Bilgi = new()
    {
        WindowsAd = "Windows 11 Pro",
        WindowsBuild = 26200,
        Sac = SacDurumu.Acik,
        RamToplamMb = 16384,
        RamBosMb = 5300,
        Diskler = [new DiskBilgisi { Kok = "C:", Profil = true, Sistem = true, BosBayt = 42100L << 20 }]
    };
    public CakisimBilgisi Cakisim = new();
    public SistemBilgisi SistemBilgisiOku() => Bilgi;
    public CakisimBilgisi CakisimlariOku() => Cakisim;
    public Profil Hedef { get; set; }
    public Manifest Liste { get; } = Manifest.Oku();
    public readonly Dictionary<Uri, byte[]> Dosyalar = new();
    public readonly List<KomutIstegi> Komutlar = new();
    public readonly List<string> Calisan = new();
    public readonly List<string> PortAdlari = new();
    public readonly List<string> Gunluk = new();
    public readonly HashSet<string> KuruluSuruculer = new();
    public readonly HashSet<string> KuruluPaketler = new();
    public string[] SurucuEski = [];
    public IdeKurulum[] Kurulumlar = [];
    public Port[] Aygitlar = [];
    public bool IdeHata;
    public int PnpKodu;
    public string KutuphaneJson;
    public int KapatmaSayisi;
    public readonly List<string> KorumaliYollar = new();
    public readonly List<(string Yol, string Sid)> HazirlananDizinler = new();
    public readonly Dictionary<string, string> PortHatalari = new();
    public readonly Dictionary<KomutAraci, int> CikisKodlari = new();
    public Action<string> OnarimSonrasi;
    public Func<string, bool> HataAt;
    public Action<KomutIstegi> Komutta;
    public Action<string> IzinKontrolu;
    public Action<CancellationToken> Indirmede;
    public Action<string> Log;

    public OnarimOrtami()
    {
        Hedef = new Profil("ogrenci", "S-1-5-21-1", Path.Combine(KorumaliKok, "O'Brien"));
        Log = Gunluk.Add;
        using var zip = new MemoryStream();
        using (var arsiv = new ZipArchive(zip, ZipArchiveMode.Create, true))
        using (var exe = arsiv.CreateEntry("arduino-cli.exe").Open()) exe.WriteByte(42);
        foreach (var p in Liste.packages)
        {
            var veri = p.id == "arduino-cli" ? zip.ToArray() : Encoding.UTF8.GetBytes(p.id);
            Dosyalar.Add(new Uri(p.url), veri);
            p.sha256 = Convert.ToHexString(SHA256.HashData(veri));
        }
    }

    /// <summary>Uygun IDE ile gelen arduino-cli.</summary>
    public void IdeCliKoy()
    {
        var cli = Path.Combine(GenelIdeDizini, "resources", "app", "lib", "backend", "resources", "arduino-cli.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(cli));
        File.WriteAllBytes(cli, []);
    }

    public void Dispose() => Directory.Delete(KorumaliKok, true);
    public OnarimMotoru Motor(Func<string, bool> sor = null) =>
        new(Hedef, Liste, this, this, this, sor, Log, sor != null);

    public IEnumerable<string> SurucuSurumleri(string ad)
    {
        if (KuruluSuruculer.Contains(ad)) return [Liste.Bul(ad).version];
        return SurucuEski.Contains(ad) ? ["1.0.0.0"] : [];
    }

    public IEnumerable<Port> Portlar() => Aygitlar;
    public IEnumerable<IdeKurulum> IdeKurulumlari() =>
        IdeHata ? throw new IOException("kayıt defteri okunamadı") : Kurulumlar;
    public IEnumerable<string> PaketSurumleri(Paket paket) =>
        KuruluPaketler.Contains(paket.id) ? [paket.version] : [];

    public void Indir(Uri url, Stream hedef, CancellationToken iptal, Action<IndirmeDurumu> bildir, long? beklenenBoyut = null)
    {
        hedef.Write(Dosyalar[url]);
        Indirmede?.Invoke(iptal);
        var boyut = Dosyalar[url].LongLength;
        bildir?.Invoke(new IndirmeDurumu(boyut, boyut, TimeSpan.Zero, true));
    }

    public IKapatilacakSurec[] SurecleriListele(string[] adlar)
    {
        KapatmaSayisi++;
        return [];
    }
    public string PortSahipleriniKapat(string port, Func<string, bool> sor, Action<string> log)
    {
        if (PortHatalari.TryGetValue(port, out var hata)) return hata;
        PortAdlari.Add(port);
        Islet("port");
        return null;
    }

    public void OgrenciDiziniHazirla(string yol, string sid)
    {
        HazirlananDizinler.Add((yol, sid));
        Directory.CreateDirectory(yol);
    }

    public void OgrenciYazmaIzniDogrula(string yol, string sid)
    {
        if (Path.GetFileName(yol) == "arduino-cli.yaml") Islet("arduino-ide");
        IzinKontrolu?.Invoke(yol);
    }
    public string SistemAraci(string ad) => Path.Combine(KorumaliKok, ad);
    public void KorumaliYolDogrula(string yol)
    {
        KorumaliYollar.Add(yol);
        Yollar.BaglantiEngelle(yol);
    }

    private void Islet(string ad)
    {
        Calisan.Add(ad);
        if (HataAt?.Invoke(ad) == true) throw new IOException(ad + " hatası");
        OnarimSonrasi?.Invoke(ad);
    }

    public static byte[] Dizin(Paket p, params string[] ozetler)
    {
        var platform = new
        {
            architecture = p.id.Split(':')[1],
            p.version,
            archiveFileName = Path.GetFileName(new Uri(p.url).AbsolutePath),
            checksum = "SHA-256:" + p.sha256
        };
        var systems = ozetler.Select(o => new { archiveFileName = "arac.zip", checksum = "SHA-256:" + o });
        var uretici = new { name = p.id.Split(':')[0], platforms = new[] { platform }, tools = new[] { new { systems } } };
        return JsonSerializer.SerializeToUtf8Bytes(new { packages = new[] { uretici } });
    }

    public KomutSonucu HamCalistir(KomutIstegi istek)
    {
        Komutlar.Add(istek);
        Komutta?.Invoke(istek);
        if (CikisKodlari.TryGetValue(istek.Arac, out int kod)) return new KomutSonucu(kod, "", "");
        var arg = istek.Arguman.Split('"');
        switch (istek.Arac)
        {
            case KomutAraci.Expand:
                var surucu = Liste.Bul(File.ReadAllText(arg[1]));
                File.WriteAllText(Path.Combine(arg[3], surucu.inf), surucu.id);
                break;
            case KomutAraci.Pnputil:
                var ad = File.ReadAllText(arg[1]);
                Islet(ad);
                if (PnpKodu == 0) KuruluSuruculer.Add(ad);
                return new KomutSonucu(PnpKodu, "", "");
            case KomutAraci.ArduinoCli when istek.Arguman.EndsWith("lib list --json"):
                return new KomutSonucu(0, KutuphaneJson, "");
            case KomutAraci.ArduinoCli when istek.Arguman.Contains(" lib "):
                break;
            case KomutAraci.ArduinoCli when istek.Arguman.EndsWith("update-index"):
                foreach (var p in Liste.packages.Where(p => p.index != null))
                    File.WriteAllBytes(Path.Combine(Hedef.Arduino15, Path.GetFileName(new Uri(p.index).AbsolutePath)), Dizin(p));
                break;
            case KomutAraci.ArduinoCli:
                var id = istek.Arguman.Split(' ').Last().Split('@')[0];
                Islet(id);
                KuruluPaketler.Add(id);
                break;
        }
        return new KomutSonucu(0, "", "");
    }

    public KomutSonucu Calistir(KomutIstegi istek) =>
        KomutPolitikasi.Uygula(istek, HamCalistir(istek), Log);
}
