using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace KartOnar
{
    internal sealed partial class AnaPencere
    {
        private static readonly DateTime surecBaslangici = SurecBaslangici();
        // İlk taramadan sonra null olur.
        private SureKaydi acilis = new SureKaydi("Açılış, süreç " + surecBaslangici.ToString("HH:mm:ss"),
            () => DateTime.Now - surecBaslangici);
        private readonly TakilmaOlcumu takilma = new TakilmaOlcumu();
        private string oncekiIslem;

        private static DateTime SurecBaslangici()
        {
            using (var surec = Process.GetCurrentProcess()) return surec.StartTime;
        }

        // Uykuda geçen süreyi saymaz; bilgisayarın uyuması takılma görünmez.
        [DllImport("kernel32.dll")]
        private static extern bool QueryUnbiasedInterruptTime(out ulong zaman);

        private static TimeSpan UyanikSure()
        {
            QueryUnbiasedInterruptTime(out var zaman);
            return TimeSpan.FromTicks((long)zaman);
        }

        private void AkitVurusu()
        {
            takilma.Vurus(UyanikSure(), akit.Interval, oncekiIslem);
            GunluguAkit();
            takilma.Vurus(UyanikSure(), 0, "günlük paneli");
            oncekiIslem = ekran.Bosta ? "boşta" : bilgi.Text;
        }

        private void TakilmalariYaz()
        {
            var satir = takilma.Al();
            if (satir != null) oturum.Kaydet(satir);
        }

        private void AcilisSuresiniYaz()
        {
            if (acilis == null) return;
            acilis.Isaretle("tarama");
            oturum.Kaydet(acilis.ToString());
            acilis = null;
        }

        // Süreler düğmeye basıldığı andan başlar. Kod arka planda alınır; ekran onu beklemez.
        private async Task DestekSuresiniYaz(SureKaydi sure, bool kodBekle)
        {
            if (kodBekle)
            {
                try { await uzakDestek.KodIslemi; }
                catch (Exception) { /* Kod alma hatası ayrıca bildirilir. */ }
                if (IsDisposed) return;
                if (uzakDestek.Gorunum(DateTime.Now, false).KodVar) sure.Isaretle("kod");
            }
            sure.Isaretle("toplam");
            oturum.Kaydet(sure.ToString());
        }
    }
}
