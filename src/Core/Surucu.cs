using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace DeneyapOnar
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
            eslesti = false;
            string surum = null;
            foreach (var satir in satirlar)
            {
                var icerik = satir.Split(';')[0];
                if (!eslesti)
                    foreach (var id in kimlikler)
                        if (icerik.IndexOf(id, StringComparison.OrdinalIgnoreCase) >= 0) { eslesti = true; break; }
                if (surum == null)
                {
                    var m = Regex.Match(icerik, @"^\s*DriverVer\s*=\s*[^,]*,\s*([^\s,]+)",
                        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                    if (m.Success) surum = m.Groups[1].Value;
                }
            }
            return eslesti ? surum ?? "Bilinmiyor" : null;
        }

        /// <summary>Açılan CAB içindeki INF yolu. Yalnız manifestteki çıplak dosya adı kabul edilir.</summary>
        public static string InfYolu(string dizin, Paket paket)
        {
            if (paket.inf == null || !Regex.IsMatch(paket.inf, @"\A[A-Za-z0-9_.-]+\.inf\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                throw new InvalidDataException("Geçersiz INF adı: " + paket.id);
            return Path.Combine(dizin, paket.inf);
        }

        /// <summary>
        /// Doğrulanmış CAB'ı geçici dizine açar ve INF'i pnputil ile kurar. Geçici dizin her durumda silinir.
        /// calistir(arac, argüman) ham çıkış kodunu döndürür.
        /// </summary>
        public static bool Kur(Paket paket, string cab, string gecici, Func<string, string, int> calistir, Action<string> log,
            Action<string> dogrula = null)
        {
            if (Directory.Exists(gecici)) throw new IOException("Geçici dizin zaten var: " + gecici);
            Directory.CreateDirectory(gecici);
            try
            {
                dogrula?.Invoke(gecici);
                log("CAB açılıyor " + cab);
                KomutPolitikasi.Degerlendir(KomutAraci.Expand, calistir("expand", "-F:* \"" + cab + "\" \"" + gecici + "\""));
                var inf = InfYolu(gecici, paket);
                if (!File.Exists(inf)) throw new FileNotFoundException("CAB içinde INF yok: " + paket.inf);
                dogrula?.Invoke(inf);
                log("INF " + inf);
                var karar = KomutPolitikasi.Degerlendir(KomutAraci.Pnputil,
                    calistir("pnputil", "/add-driver \"" + inf + "\" /install"));
                if (karar.Bilgi != null) log(karar.Bilgi);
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
