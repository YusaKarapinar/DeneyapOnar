using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace KartOnar
{
    /// <summary>
    /// arduino-cli 1.6.1, 60 MB'ı aşan library_index.json dosyasını kurduğu her kütüphane için yeniden okur.
    /// Bu sınıf yalnız istenen kütüphaneleri ve bağımlılıklarını taşıyan küçük bir katalog çıkarır.
    /// Kayıtlar değiştirilmeden aktarılır; adres ve SHA256 özgün kayıttaki gibi kalır.
    /// </summary>
    internal static class KutuphaneKatalogu
    {
        // Kök nesne, "libraries" dizisi, kütüphane kaydı.
        private const int KayitDerinligi = 3;
        // 2026-12'de dosya 62 MB, en uzun kayıt yaklaşık 4 bin karakter.
        private const long EnBuyukDosya = 256L << 20;
        private const int EnUzunKayit = 1 << 20;

        internal static string Daralt(Stream katalog, IEnumerable<string> adlar, CancellationToken iptal = default)
        {
            if (katalog.Length > EnBuyukDosya) throw new InvalidDataException("Kütüphane kataloğu çok büyük.");
            var bagimliliklar = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            Tara(katalog, (ad, gerekenler, metin) =>
            {
                if (!bagimliliklar.TryGetValue(ad, out var kume))
                    bagimliliklar[ad] = kume = new HashSet<string>(StringComparer.Ordinal);
                kume.UnionWith(gerekenler);
            }, iptal);

            var secilen = new HashSet<string>(StringComparer.Ordinal);
            var kuyruk = new Queue<string>(adlar);
            while (kuyruk.Count > 0)
            {
                var ad = kuyruk.Dequeue();
                if (secilen.Contains(ad)) continue;
                if (!bagimliliklar.TryGetValue(ad, out var gerekenler))
                    throw new InvalidDataException("Kütüphane katalogda bulunamadı: " + ad);
                secilen.Add(ad);
                foreach (var g in gerekenler) kuyruk.Enqueue(g);
            }

            var kayitlar = new List<string>();
            Tara(katalog, (ad, gerekenler, metin) =>
            {
                if (secilen.Contains(ad)) kayitlar.Add(metin.ToString());
            }, iptal);
            return "{\"libraries\":[" + string.Join(",", kayitlar) + "]}";
        }

        /// <summary>Her kaydın adını, içindeki bağımlılık adlarını ve ham metnini verir. Belleğe tek kayıt alır.</summary>
        private static void Tara(Stream katalog, Action<string, List<string>, StringBuilder> kayit,
            CancellationToken iptal)
        {
            katalog.Position = 0;
            var oku = new StreamReader(katalog, Encoding.UTF8);
            var tampon = new char[81920];
            var metin = new StringBuilder();
            var gerekenler = new List<string>();
            string ad = null;
            int derinlik = 0, dizge = 0, n;
            bool dizgede = false, kacis = false, adAnahtari = false, degerBekleniyor = false;
            while ((n = oku.Read(tampon, 0, tampon.Length)) > 0)
            {
                iptal.ThrowIfCancellationRequested();
                if (metin.Length > EnUzunKayit) throw new InvalidDataException("Kütüphane kaydı çok uzun.");
                for (int i = 0; i < n; i++)
                {
                    char c = tampon[i];
                    if (!dizgede && (c == '{' || c == '['))
                    {
                        derinlik++;
                        degerBekleniyor = false;
                        if (derinlik == KayitDerinligi)
                        {
                            metin.Clear();
                            gerekenler.Clear();
                            ad = null;
                        }
                    }
                    if (derinlik >= KayitDerinligi) metin.Append(c);
                    if (dizgede)
                    {
                        if (kacis) kacis = false;
                        else if (c == '\\') kacis = true;
                        else if (c == '"')
                        {
                            dizgede = false;
                            if (derinlik < KayitDerinligi) continue;
                            int uzunluk = metin.Length - 1 - dizge;
                            if (degerBekleniyor && adAnahtari)
                            {
                                // Kaçışlı ad çözülmez; istenen adlarda kaçış yoktur.
                                var deger = metin.ToString(dizge, uzunluk);
                                if (derinlik == KayitDerinligi) ad = deger;
                                else gerekenler.Add(deger);
                            }
                            adAnahtari = !degerBekleniyor && uzunluk == 4 && metin[dizge] == 'n' &&
                                metin[dizge + 1] == 'a' && metin[dizge + 2] == 'm' && metin[dizge + 3] == 'e';
                        }
                        continue;
                    }
                    switch (c)
                    {
                        case '"':
                            dizgede = true;
                            dizge = metin.Length;
                            break;
                        case ':':
                            degerBekleniyor = true;
                            break;
                        case ',':
                            degerBekleniyor = false;
                            break;
                        case '}':
                        case ']':
                            if (derinlik == KayitDerinligi && ad != null) kayit(ad, gerekenler, metin);
                            derinlik--;
                            degerBekleniyor = false;
                            break;
                    }
                }
            }
            if (derinlik != 0 || dizgede) throw new InvalidDataException("Kütüphane kataloğu yarım.");
        }
    }
}
