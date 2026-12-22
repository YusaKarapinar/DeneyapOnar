using System;
using System.Globalization;

namespace KartOnar
{
    /// <summary>Süre kararlarının okuyup yazdığı yer. Uygulaması karar vermez; Windows'ta WindowsSureOrtami'dir.</summary>
    internal interface ISureOrtami
    {
        DateTime UtcSimdi { get; }

        /// <summary>Açılıştan beri geçen milisaniye, uyku dahil.</summary>
        long Tik { get; }

        bool HizmetCalisiyorMu();

        /// <summary>Kurulu hizmet aynı programı aynı betikle mi çalıştırıyor? Yalnız hizmet varken sorulur.</summary>
        bool HizmetAyniMi(string program, string betik);

        void HizmetiKaldir(bool sureciBekle);

        /// <summary>Hizmeti otomatik başlayacak biçimde kaydeder, başlatmaz.</summary>
        void HizmetiKur(string program, string betik);

        void HizmetiBaslat();

        /// <summary>Kayıt yoksa veya bozuksa null verir.</summary>
        BitisKaydi KayitOku();

        void KayitYaz(BitisKaydi kayit);

        /// <summary>Yedek süre görevi yoksa null verir.</summary>
        SureGorevi GorevOku();

        void GorevleriKaydet(string betik, DateTimeOffset bitis);

        /// <summary>Süren kapatmanın bitmesini bekler. Sınır dolarsa hata verir.</summary>
        void KapatmayiBekle(TimeSpan sinir);
    }

    /// <summary>Yedek süre görevinin bitişle ilgili alanları.</summary>
    internal sealed class SureGorevi
    {
        /// <summary>Görev, hizmetle aynı anda çalışmasın diye gerçek bitişten bu kadar sonra tetiklenir.</summary>
        public const int YedekPayiDakika = 2;

        private const string bitisBasi = "Destek bitisi: ";
        private readonly string aciklama;
        private readonly DateTime tetik;

        public SureGorevi(string aciklama, DateTime tetik)
        {
            this.aciklama = aciklama;
            this.tetik = tetik;
        }

        public static string Zaman(DateTimeOffset bitis) => bitis.UtcDateTime.ToString("o", CultureInfo.InvariantCulture);

        /// <summary>Yedek payı içermeyen gerçek bitişi taşır.</summary>
        public static string Aciklama(DateTimeOffset bitis) => bitisBasi + Zaman(bitis);

        /// <summary>Gerçek bitiş, yerel saatle. Eski sürüm ve pilot görevi açıklama yazmaz ve tam bitişte tetiklenir.</summary>
        public DateTime Bitis =>
            aciklama != null && aciklama.StartsWith(bitisBasi, StringComparison.Ordinal) &&
            DateTime.TryParse(aciklama.Substring(bitisBasi.Length), CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind, out var bitis) ? bitis.ToLocalTime() : tetik;
    }

    /// <summary>
    /// Uzak desteğin ne zaman kapanacağına, süreyi kimin izlediğine ve eski sürümün süresinin nasıl devralınacağına
    /// karar verir. Süreyi geçici hizmet izler, zamanlanmış görevler yedektir.
    /// Hata veren her çağrıda destek açık bırakılmamalıdır; kapatmak çağıranın işidir.
    /// </summary>
    internal sealed class DestekSuresi
    {
        private static readonly TimeSpan KapatmaSiniri = TimeSpan.FromMinutes(2);
        private readonly ISureOrtami ortam;
        private readonly Action<string> log;

        public DestekSuresi(ISureOrtami ortam, Action<string> log = null)
        {
            this.ortam = ortam;
            this.log = log ?? (_ => { });
        }

        private DateTime Simdi => ortam.UtcSimdi.ToLocalTime();

        /// <summary>Önce hizmet, sonra yedek görevler. Hizmet başlamazsa görevlerdeki eski süre uzatılmaz.</summary>
        public void Kaydet(string program, string betik, DateTimeOffset bitis)
        {
            Baslat(program, betik, bitis);
            ortam.GorevleriKaydet(betik, bitis);
        }

        /// <summary>
        /// Hizmeti kurup başlatır. Aynı program çalışıyor ve süresi dolmadıysa hizmete dokunmaz, yalnız bitişi yeniler.
        /// Süresi dolan hizmet kapatmaya başlamış olabilir. Betiğin yeni kaydı silmemesi için önce o sürecin bitmesi beklenir.
        /// </summary>
        internal void Baslat(string program, string betik, DateTimeOffset bitis)
        {
            if (BitisOku() > Simdi.AddSeconds(10) && ortam.HizmetAyniMi(program, betik))
            {
                BitisYaz(bitis);
                return;
            }
            ortam.HizmetiKaldir(sureciBekle: true);
            try
            {
                ortam.HizmetiKur(program, betik);
                BitisYaz(bitis);
                ortam.HizmetiBaslat();
            }
            catch (Exception)
            {
                // Yarım kalan kayıt sonraki açılışta kendiliğinden başlamasın. Asıl hata bildirilir.
                try { ortam.HizmetiKaldir(sureciBekle: false); }
                catch (Exception) { }
                throw;
            }
        }

        private void BitisYaz(DateTimeOffset bitis) => ortam.KayitYaz(new BitisKaydi(bitis.UtcTicks,
            ortam.Tik + (long)(bitis.UtcDateTime - ortam.UtcSimdi).TotalMilliseconds));

        /// <summary>Süreyi izleyen hizmet çalışıyorsa yerel saatle bitişi, yoksa null verir.</summary>
        public DateTime? BitisOku()
        {
            if (!ortam.HizmetCalisiyorMu()) return null;
            var kayit = ortam.KayitOku();
            return kayit == null ? (DateTime?)null : YerelBitis(kayit, ortam.UtcSimdi, ortam.Tik);
        }

        /// <summary>
        /// İki sınırdan önce dolanı yerel saatle verir. Beş saniyeye kadar fark, ölçüm payı sayılır. Pay yalnız
        /// uygulamanın gösterdiği bitiş içindir; hizmet <see cref="BitisKaydi.Doldu"/> kuralını kullanır.
        /// </summary>
        internal static DateTime YerelBitis(BitisKaydi kayit, DateTime utcSimdi, long tik)
        {
            var saat = new DateTime(kayit.UtcTicks, DateTimeKind.Utc);
            var sayac = utcSimdi.AddMilliseconds(kayit.Tik - tik);
            return (sayac < saat.AddSeconds(-5) ? sayac : saat).ToLocalTime();
        }

        /// <summary>
        /// Gösterilecek bitiş. Hizmeti kurmayan eski sürüm veya pilot betiği süreyi yalnız görevde tutar;
        /// hizmetten okunamayan süre de görevden alınır.
        /// </summary>
        public DateTime? DurumBitisiOku()
        {
            DateTime? bitis = null;
            try { bitis = BitisOku(); }
            catch (Exception hata) { log("Destek süresi okunamadı. " + hata.Message); }
            return bitis ?? ortam.GorevOku()?.Bitis;
        }

        /// <summary>
        /// Yedek görev de kapatmayı başlatabilir. Önce bitmesi beklenir; süreyi izleyen kalmadıysa hata verilir.
        /// </summary>
        public void IzleniyorDogrula()
        {
            ortam.KapatmayiBekle(KapatmaSiniri);
            if (!(BitisOku() > Simdi))
                throw new InvalidOperationException("Destek süresini izleyen hizmet çalışmıyor.");
        }

        /// <summary>TCP 22 engelini yalnız süre izlenirken kaldırır.</summary>
        public void EngeliKaldir(Action kaldir)
        {
            IzleniyorDogrula();
            kaldir();
            // Bu arada başlayan kapatma sshd yeniden açılmadan önce geçmiş olabilir. Hata, desteği kapattırır.
            IzleniyorDogrula();
        }

        /// <summary>
        /// Destek eski sürümle açıldıysa süre yalnız görevdedir ve diskteki kapat.ps1 tünel hizmetini tanımaz.
        /// Kalan süre uzatılmadan hizmete geçer; eski tünel görevi varsa kaldırılır.
        /// </summary>
        public void Devral(Func<string> betikHazirla, Func<string> programHazirla, Action tuneliDurdur)
        {
            if (BitisOku() != null) return;
            var bitis = ortam.GorevOku()?.Bitis;
            if (!(bitis > Simdi)) throw new InvalidOperationException("SSH süresi doldu.");
            var betik = betikHazirla();
            Kaydet(programHazirla(), betik, new DateTimeOffset(bitis.Value));
            tuneliDurdur();
        }
    }
}
