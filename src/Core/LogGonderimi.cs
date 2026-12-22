using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;

namespace KartOnar
{
    public sealed class LogPaketi
    {
        public string bilgisayar, surum, commit, windows, log;
        public Satir[] teshis;
        /// <summary>Atölye numarası ve kurulum kimliği. Eski sürümlerde ve numara girilmemişse yoktur.</summary>
        public int? numara;
        public string kimlik;
        /// <summary>Yalnız tünel kaydında: desteğin kapanacağı Unix zamanı.</summary>
        public long? bitis;
        /// <summary>Onay penceresi olmadan, adları gizlenerek gönderilen kayıt. Kutu bunlara daha düşük kota uygular.</summary>
        public bool? otomatik;
        public sealed class Satir { public string ad, durum, mesaj; }
    }

    public sealed class LogSonucu
    {
        public string kod, url, silinme, dosya, zaman, sonuc;
    }

    public interface ILogAktarici { string KokAdres { get; } string Gonder(byte[] json); }

    public static class LogGonderimi
    {
        public const int Sinir = 1048576;
        public static bool Adres(string url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
            uri.Scheme == "https" && uri.UserInfo == "" && uri.PathAndQuery == "/" && uri.Fragment == "";

        internal static byte[] Yaz<T>(T veri)
        {
            using (var s = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(T)).WriteObject(s, veri);
                return s.ToArray();
            }
        }

        internal static T Oku<T>(byte[] veri)
        {
            using (var s = new MemoryStream(veri))
                return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(s);
        }

        public static byte[] HazirlaJson(LogPaketi p)
        {
            var json = Yaz(p);
            if (json.Length <= Sinir) return json;
            var kopya = new LogPaketi { bilgisayar = p.bilgisayar, surum = p.surum, commit = p.commit, windows = p.windows, teshis = p.teshis, numara = p.numara, kimlik = p.kimlik, bitis = p.bitis, otomatik = p.otomatik };
            int alt = Math.Max(0, p.log.Length - Sinir), ust = p.log.Length;
            byte[] uygun = null;
            while (alt <= ust)
            {
                int orta = alt + (ust - alt) / 2;
                int bas = orta < p.log.Length && char.IsLowSurrogate(p.log[orta]) ? orta + 1 : orta;
                kopya.log = "_Log başı 1 MB sınırı için kırpıldı._\n" + p.log.Substring(bas);
                var aday = Yaz(kopya);
                if (aday.Length > Sinir) alt = orta + 1;
                else { uygun = aday; ust = orta - 1; }
            }
            return uygun ?? throw new InvalidDataException("Teşhis 1 MB sınırını aşıyor.");
        }

        internal static bool KodGecerli(string kod) => Regex.IsMatch(kod ?? "", @"\A[2-9A-HJ-KM-NP-Z]{6}\z");

        public static LogSonucu SonucOku(string json, string kokAdres)
        {
            var s = Oku<LogSonucu>(Encoding.UTF8.GetBytes(json));
            if (!KodGecerli(s?.kod) ||
                !Uri.TryCreate(s.url, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
                uri.AbsolutePath != "/log/" + s.kod || !DateTimeOffset.TryParse(s.silinme, out _))
                throw new InvalidDataException("Log yanıtı geçersiz.");
            if (!Adres(kokAdres) || s.url != kokAdres.TrimEnd('/') + "/log/" + s.kod)
                throw new InvalidDataException("Beklenmeyen log adresi.");
            return s;
        }
    }

    public sealed class LogKuyrugu
    {
        private readonly string dizin, defter;
        public LogKuyrugu(string kok)
        {
            dizin = Path.Combine(kok, "kuyruk");
            defter = Path.Combine(kok, "logs", "gonderilenler.json");
            Yollar.BaglantiEngelle(dizin);
            Yollar.BaglantiEngelle(defter);
        }

        private string[] Bekleyenler() => Directory.GetFiles(dizin, "*.json").OrderBy(x => x, StringComparer.Ordinal).ToArray();
        public int Adet => Bekleyenler().Length;

        public const int SaklamaGunu = 90;
        public const long AzamiToplamBayt = 50L * 1024 * 1024;

        public static void Temizle(string logs, DateTime? simdiUtc = null, long azamiBayt = AzamiToplamBayt)
        {
            Yollar.BaglantiEngelle(logs);
            var esik = (simdiUtc ?? DateTime.UtcNow).AddDays(-SaklamaGunu);
            var dosyalar = new DirectoryInfo(logs).GetFiles("*.log").OrderByDescending(f => f.LastWriteTimeUtc);
            long toplam = 0;
            foreach (var f in dosyalar)
            {
                bool eski = f.LastWriteTimeUtc < esik;
                bool tasti = !eski && toplam + f.Length > azamiBayt;
                if (eski || tasti)
                {
                    Yollar.BaglantiEngelle(f.FullName);
                    f.Delete();
                }
                else toplam += f.Length;
            }
        }

        internal static void Sakla(string yol, byte[] veri)
        {
            Yollar.BaglantiEngelle(yol);
            string gecici = yol + ".tmp";
            Yollar.BaglantiEngelle(gecici);
            File.WriteAllBytes(gecici, veri);
            if (File.Exists(yol)) File.Replace(gecici, yol, null);
            else File.Move(gecici, yol);
        }

        internal Dictionary<string, byte[]> Onizle(string logYolu)
        {
            var ayni = Path.GetFileName(logYolu) + ".json";
            var sonuc = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            foreach (var yol in Bekleyenler())
            {
                Yollar.BaglantiEngelle(yol);
                if (string.Equals(Path.GetFileName(yol), ayni, StringComparison.OrdinalIgnoreCase)) continue;
                if (new FileInfo(yol).Length > LogGonderimi.Sinir) throw new InvalidDataException("Kuyruk kaydı çok büyük.");
                sonuc.Add(yol, File.ReadAllBytes(yol));
            }
            return sonuc;
        }

        public LogSonucu Gonder(string logYolu, byte[] json, ILogAktarici aktarici,
            IReadOnlyDictionary<string, byte[]> onayli = null)
        {
            if (json.Length > LogGonderimi.Sinir) throw new InvalidDataException("Log çok büyük.");
            var kilit = Path.Combine(dizin, "kilit");
            Yollar.BaglantiEngelle(kilit);
            using (File.Open(kilit, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None))
            {
                var kayitlar = File.Exists(defter) ? LogGonderimi.Oku<List<LogSonucu>>(File.ReadAllBytes(defter)) : new List<LogSonucu>();
                var ad = Path.GetFileName(logYolu);
                LogSonucu Bul(string isim) => kayitlar.LastOrDefault(k => k.dosya == isim && k.kod != null);
                LogSonucu Aktar(byte[] veri) => LogGonderimi.SonucOku(aktarici.Gonder(veri), aktarici.KokAdres);
                void Kaydet(LogSonucu s, string isim)
                {
                    s.dosya = isim;
                    s.zaman = DateTime.UtcNow.ToString("o");
                    s.sonuc = s.kod == null ? "Bekliyor" : "Gönderildi";
                    kayitlar.Add(s);
                    Sakla(defter, LogGonderimi.Yaz(kayitlar));
                }
                var yol = Path.Combine(dizin, ad + ".json");
                var sonuc = Bul(ad);
                if (sonuc == null)
                {
                    try
                    {
                        sonuc = Aktar(json);
                        Kaydet(sonuc, ad);
                    }
                    catch (WebException)
                    {
                        Sakla(yol, json);
                        foreach (var eski in Bekleyenler().Reverse().Skip(10)) File.Delete(eski);
                        Kaydet(new LogSonucu(), ad);
                        return null;
                    }
                }
                File.Delete(yol);
                foreach (var bekleyen in Bekleyenler())
                {
                    Yollar.BaglantiEngelle(bekleyen);
                    var isim = Path.GetFileNameWithoutExtension(bekleyen);
                    try
                    {
                        if (Bul(isim) == null)
                        {
                            if (new FileInfo(bekleyen).Length > LogGonderimi.Sinir) throw new InvalidDataException();
                            var veri = File.ReadAllBytes(bekleyen);
                            if (onayli != null && (!onayli.TryGetValue(bekleyen, out var gosterilen) ||
                                !veri.SequenceEqual(gosterilen))) continue;
                            Kaydet(Aktar(veri), isim);
                        }
                        File.Delete(bekleyen);
                    }
                    catch (WebException) { break; }
                }
                return sonuc;
            }
        }
    }
}
