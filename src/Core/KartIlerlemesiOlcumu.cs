using System;
using System.Collections.Generic;
using System.IO;

namespace DeneyapOnar
{
    internal sealed class KartIlerlemesiOlcumu
    {
        private readonly IReadOnlyDictionary<string, long> baslangic;
        private readonly long? toplam;
        private readonly IlerlemeHesabi hesap = new IlerlemeHesabi();
        private long onceki;

        internal KartIlerlemesiOlcumu(IReadOnlyDictionary<string, long> baslangic, long? toplam)
        {
            this.baslangic = baslangic;
            this.toplam = toplam;
        }

        internal static Dictionary<string, long> Dosyalar(string dizin)
        {
            Yollar.BaglantiEngelle(dizin);
            var dosyalar = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            foreach (var dosya in new DirectoryInfo(dizin).EnumerateFiles())
                if ((dosya.Attributes & FileAttributes.ReparsePoint) == 0)
                    dosyalar[dosya.Name] = dosya.Length;
            return dosyalar;
        }

        internal IndirmeDurumu? Olc(string dizin, TimeSpan sure)
        {
            try
            {
                long alinan = 0;
                foreach (var dosya in Dosyalar(dizin))
                {
                    baslangic.TryGetValue(dosya.Key, out var eski);
                    alinan = checked(alinan + Math.Max(0, dosya.Value - eski));
                }
                // Geçici arşiv yeniden adlandırılırken bir örnek eksik olabilir.
                if (alinan < onceki) return null;
                var durum = hesap.Olc(sure, alinan, toplam ?? 0, alinan == toplam);
                if (alinan == onceki) return null;
                onceki = alinan;
                return durum;
            }
            catch (Exception hata) when (hata is IOException || hata is UnauthorizedAccessException ||
                hata is InvalidDataException || hata is OverflowException)
            {
                return null;
            }
        }
    }
}
