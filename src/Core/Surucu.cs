using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace KartOnar
{
    public static class Surucu
    {
        /// <summary>INF satırlarında kimliklerden biri geçiyorsa DriverVer sürümünü döndürür.</summary>
        /// <remarks>
        /// Paketin kapsadığı herhangi bir kimlik yeterlidir; takılı kartın VID/PID'sine göre seçilmez.
        /// Aynı kimliği kapsayan başka üreticinin INF'i (ör. CH343SER, 1A86:7523 REV_8234) de sayılabilir;
        /// teşhis bu durumda o INF'in sürümünü gösterir.
        /// </remarks>
        public static string Surum(IEnumerable<string> satirlar, string[] kimlikler, out bool eslesti)
        {
            var bulunan = new bool[1];
            var surum = InfOku(satirlar, new[] { kimlikler }, bulunan);
            eslesti = bulunan[0];
            return eslesti ? surum : null;
        }

        internal static Dictionary<string, List<string>> Tara(Manifest manifest, IEnumerable<IEnumerable<string>> dosyalar)
        {
            var adlar = manifest.packages.Where(p => p.inf != null).Select(p => p.id).ToArray();
            var kimlikler = adlar.Select(manifest.SurucuKimlikleri).ToArray();
            var sonuc = adlar.ToDictionary(ad => ad, ad => new List<string>());
            foreach (var satirlar in dosyalar)
            {
                var bulunan = new bool[adlar.Length];
                var surum = InfOku(satirlar, kimlikler, bulunan);
                for (int i = 0; i < adlar.Length; i++)
                    if (bulunan[i]) sonuc[adlar[i]].Add(surum);
            }
            return sonuc;
        }

        private static string InfOku(IEnumerable<string> satirlar, string[][] kimlikler, bool[] bulunan)
        {
            string surum = null;
            foreach (var satir in satirlar)
            {
                int yorum = satir.IndexOf(';');
                var icerik = yorum < 0 ? satir : satir.Substring(0, yorum);
                for (int i = 0; i < kimlikler.Length; i++)
                {
                    if (bulunan[i]) continue;
                    foreach (var id in kimlikler[i])
                        if (icerik.IndexOf(id, StringComparison.OrdinalIgnoreCase) >= 0) { bulunan[i] = true; break; }
                }
                if (surum == null)
                {
                    var m = Regex.Match(icerik, @"^\s*DriverVer\s*=\s*[^,]*,\s*([^\s,]+)",
                        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                    if (m.Success) surum = m.Groups[1].Value;
                }
            }
            return surum ?? "Bilinmiyor";
        }

        /// <summary>Açılan CAB içindeki INF yolu. Yalnız manifestteki çıplak dosya adı kabul edilir.</summary>
        public static string InfYolu(string dizin, Paket paket)
        {
            if (paket.inf == null || !Regex.IsMatch(paket.inf, @"\A[A-Za-z0-9_.-]+\.inf\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                throw new InvalidDataException("Geçersiz INF adı: " + paket.id);
            return Path.Combine(dizin, paket.inf);
        }

        internal static KomutIstegi ExpandIstegi(string expand, string cab, string gecici) =>
            new KomutIstegi(KomutAraci.Expand, expand, "-F:* \"" + cab + "\" \"" + gecici + "\"");

        internal static KomutIstegi PnpIstegi(string pnputil, string inf) =>
            new KomutIstegi(KomutAraci.Pnputil, pnputil, "/add-driver \"" + inf + "\" /install");

        /// <summary>
        /// Doğrulanmış CAB'ı geçici dizine açar ve INF'i pnputil ile kurar. Geçici dizin her durumda silinir.
        /// </summary>
        public static bool Kur(Paket paket, string cab, string gecici, IKomut komut,
            Func<string, string> sistemAraci, Action<string> log,
            Action<string> dogrula = null, Action<TimeSpan> kalpAtisi = null)
        {
            var expand = sistemAraci("expand.exe");
            var pnputil = sistemAraci("pnputil.exe");
            if (Directory.Exists(gecici)) throw new IOException("Geçici dizin zaten var: " + gecici);
            Directory.CreateDirectory(gecici);
            try
            {
                dogrula?.Invoke(gecici);
                log("CAB açılıyor " + cab);
                var ac = ExpandIstegi(expand, cab, gecici);
                ac.KalpAtisi = kalpAtisi;
                komut.Calistir(ac);
                var inf = InfYolu(gecici, paket);
                if (!File.Exists(inf)) throw new FileNotFoundException("CAB içinde INF yok: " + paket.inf);
                dogrula?.Invoke(inf);
                log("INF " + inf);
                var kur = PnpIstegi(pnputil, inf);
                kur.KalpAtisi = kalpAtisi;
                var karar = komut.Calistir(kur);
                return karar.YenidenBaslat;
            }
            finally
            {
                try { Directory.Delete(gecici, true); log("Geçici dizin silindi " + gecici); }
                catch (Exception hata) when (hata is IOException || hata is UnauthorizedAccessException)
                { log("Geçici dizin silinemedi: " + hata.Message); }
            }
        }
    }
}
