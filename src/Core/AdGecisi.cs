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
                log("Eski veri dizini yedeğe taşındı: " + eski + " → " + hedef);
            }
            catch (Exception hata) when (hata is IOException || hata is UnauthorizedAccessException || hata is InvalidDataException)
            {
                log("Eski veri dizini yedeğe taşınamadı: " + eski + ". " + hata.Message);
            }
        }

        /// <summary>İşaret yoksa SSH adlarını geçirir; geçiş veya güvenli kapatma tamamlanınca işaretler.</summary>
        public static void Ssh(Func<bool> isaretVar, Action isaretle, Func<bool> gecir)
        {
            if (isaretVar()) return;
            if (gecir()) isaretle();
        }
    }
}
