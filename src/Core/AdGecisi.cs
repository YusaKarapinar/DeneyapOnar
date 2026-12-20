using System;
using System.IO;

namespace KartOnar
{
    /// <summary>Geçiş için dosya sistemi erişimi. Bağlantılar izlenmez.</summary>
    public interface IGecisDizini
    {
        /// <summary>Yol bir dizin veya dizin bağlantısı (junction, symlink) olarak var mı?</summary>
        bool Var(string yol);

        /// <summary>Yol bağlantı değil ve sahibi Yöneticiler, SYSTEM veya geçerli hesap.</summary>
        bool Guvenilir(string yol);

        /// <summary>Güvenilmeyen dizini sahiplenip kilitler ve kullanılmayan bir ada taşır; bağlantıyı kaldırır.</summary>
        void Ayir(string yol);

        void Tasi(string kaynak, string hedef);

        /// <summary>Dizini yalnız Yöneticiler ve SYSTEM yazacak biçimde kilitler; miras kapatılır.</summary>
        void Kilitle(string yol);
    }

    public enum IsaretDurumu { Yok, Guvenilir, Guvenilmez }

    /// <summary>Korumalı kökteki geçiş işareti dosyası.</summary>
    public interface IGecisIsareti
    {
        /// <summary>Bağlantı, dizin veya sahibi/ACL'i güvenilmeyen dosya Guvenilmez sayılır.</summary>
        IsaretDurumu Oku();
        void Kaldir();
        void Yaz();
    }

    /// <summary>
    /// Eski ad (DeneyapOnar) altında oluşmuş verilerin KartOnar adına tek seferlik geçişi.
    /// Veri dizini tek bir taşımayla geçer; yarıda kalan geçiş sonraki açılışta yeniden denenir.
    /// </summary>
    public static class AdGecisi
    {
        public const string EskiAd = "DeneyapOnar";

        /// <summary>SSH görev ve kural geçişi tamamlanınca korumalı kökte oluşturulur.</summary>
        public const string SshIsareti = "ad-gecisi-ssh.tamam";

        /// <summary>
        /// Eski kök varsa ve yeni kök yoksa eski kökü yeni ada taşır. Taşındıysa true döner.
        /// Yeni kökün güvenilirliği çağırandan önce denetlenmiş olmalıdır.
        /// Taşıma hatası yukarı iletilir; çağıran yeni kökü bu çalıştırmada oluşturmamalıdır.
        /// </summary>
        /// <summary>
        /// Yeni kök oluşturulduktan hemen sonra çağrılır. Denetim ile oluşturma arasında konan bağlantı
        /// veya standart kullanıcının oluşturduğu dizin sahiplenilmez; işlem durur, sonraki açılış ayırır.
        /// </summary>
        public static void KokuDogrula(IGecisDizini dizin, string kok)
        {
            if (!dizin.Guvenilir(kok))
                throw new UnauthorizedAccessException("Veri dizini bağlantı veya sahibi güvenilir değil: " + kok);
        }

        public static bool VeriDizini(IGecisDizini dizin, string eski, string yeni, Action<string> log)
        {
            if (!dizin.Var(eski)) return false;
            if (!dizin.Guvenilir(eski))
            {
                log("Eski veri dizini güvenilir değil, taşınmadı: " + eski);
                dizin.Ayir(eski);
                return false;
            }
            // İki kök birden varsa eski kök, yeni kök hazırlandıktan sonra EskiyiYedegeAl ile arşivlenir.
            if (dizin.Var(yeni)) return false;
            try { dizin.Tasi(eski, yeni); }
            catch (Exception hata) when (hata is IOException || hata is UnauthorizedAccessException)
            {
                throw new IOException("Eski veri dizini taşınamadı: " + eski +
                    ". Açık uygulama pencerelerini kapatıp yeniden deneyin. " + hata.Message, hata);
            }
            log("Veri dizini taşındı: " + eski + " → " + yeni);
            return true;
        }

        /// <summary>
        /// Yeni kök hazırlandıktan sonra hâlâ duran eski kökü yeni kökün yedek dizinine taşır.
        /// Örneğin taşıma başarısız olup kapatma yolu yeni kökü oluşturduysa iki kök birden kalır.
        /// Hata yalnız günlüğe yazılır; sonraki açılışta yinelenir.
        /// </summary>
        public static void EskiyiYedegeAl(IGecisDizini dizin, string eski, string yedek, Action<string> log)
        {
            if (!dizin.Var(eski)) return;
            try
            {
                if (!dizin.Guvenilir(eski))
                {
                    log("Eski veri dizini güvenilir değil, taşınmadı: " + eski);
                    dizin.Ayir(eski);
                    return;
                }
                var hedef = Path.Combine(yedek, EskiAd + "-" + Guid.NewGuid().ToString("N"));
                dizin.Tasi(eski, hedef);
                // Taşınan ağaç eski kökün ACL'ini taşır; yedekte yalnız Yöneticiler ve SYSTEM yazabilmeli.
                dizin.Kilitle(hedef);
                log("Eski veri dizini yedeğe taşındı: " + eski + " → " + hedef);
            }
            catch (Exception hata) when (hata is IOException || hata is UnauthorizedAccessException || hata is InvalidDataException)
            {
                log("Eski veri dizini yedeğe taşınamadı: " + eski + ". " + hata.Message);
            }
        }

        /// <summary>
        /// Güvenilir işaret yoksa SSH adlarını geçirir; geçiş veya güvenli kapatma tamamlanınca işaretler.
        /// Güvenilmeyen işaret (öğrencinin koyduğu dosya, dizin veya bağlantı) kaldırılır ve geçiş çalışır.
        /// İşaret yazılamazsa yalnız günlüğe yazılır; geçiş sonraki açılışta yinelenir.
        /// </summary>
        public static void Ssh(IGecisIsareti isaret, Func<bool> gecir, Action<string> log)
        {
            var durum = isaret.Oku();
            if (durum == IsaretDurumu.Guvenilir) return;
            if (durum == IsaretDurumu.Guvenilmez)
            {
                log("Güvenilmeyen geçiş işareti kaldırılıyor: " + SshIsareti);
                isaret.Kaldir();
            }
            if (!gecir()) return;
            try { isaret.Yaz(); }
            catch (Exception hata) when (hata is IOException || hata is UnauthorizedAccessException || hata is InvalidDataException)
            {
                log("Geçiş işareti yazılamadı: " + hata.Message);
            }
        }
    }
}
