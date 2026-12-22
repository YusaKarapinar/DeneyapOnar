using System;

namespace KartOnar
{
    /// <summary>
    /// Destek süresinin kayıt defterindeki biçimi ve dolma kuralı. Uygulama yazar, süreyi izleyen hizmet okur.
    /// hizmet/ projesi bu dosyayı bağlı kaynak olarak derler; yalnız System kullanın, başka dosyaya bağlamayın.
    /// Kayıt, hizmet anahtarının altındaki geçici (volatile) anahtarda iki QWORD değerdir. Adlar ve türler
    /// eski sürümlerle ortaktır, değiştirmeyin.
    /// </summary>
    internal sealed class BitisKaydi
    {
        private const string BitisAdi = "Bitis", TikAdi = "BitisTik";

        /// <summary>Duvar saati sınırı, UTC.</summary>
        public long UtcTicks { get; }

        /// <summary>Açılıştan beri geçen süre (GetTickCount64) sınırı, milisaniye. Saat geri alınınca değişmez.</summary>
        public long Tik { get; }

        public BitisKaydi(long utcTicks, long tik)
        {
            UtcTicks = utcTicks;
            Tik = tik;
        }

        public static string AnahtarYolu(string hizmet) => HizmetYolu(hizmet) + @"\" + AltAnahtar;
        public static string HizmetYolu(string hizmet) => @"SYSTEM\CurrentControlSet\Services\" + hizmet;
        public const string AltAnahtar = "Sure";

        /// <summary>Değerlerden biri yoksa veya türü yanlışsa null verir.</summary>
        public static BitisKaydi Oku(Func<string, object> deger) =>
            deger(BitisAdi) is long bitis && deger(TikAdi) is long tik ? new BitisKaydi(bitis, tik) : null;

        public void Yaz(Action<string, long> yaz)
        {
            yaz(TikAdi, Tik);
            yaz(BitisAdi, UtcTicks);
        }

        /// <summary>İki sınır ayrı ayrı geçerlidir; önce dolan desteği bitirir. Ölçüm payı yoktur.</summary>
        public bool Doldu(DateTime utcSimdi, long tik) => utcSimdi.Ticks >= UtcTicks || tik >= Tik;

        /// <summary>Hizmetin kapatma kararı. Kayıt yoksa, bozuksa veya okunamıyorsa destek kapatılır.</summary>
        public static bool Kapatilmali(Func<BitisKaydi> oku, Func<DateTime> utcSimdi, Func<long> tik)
        {
            try
            {
                var kayit = oku();
                return kayit == null || kayit.Doldu(utcSimdi(), tik());
            }
            catch (Exception) { return true; }
        }
    }
}
