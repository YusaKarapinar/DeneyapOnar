using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace KartOnar
{
    internal sealed partial class AnaPencere
    {
        // Pencere kapandıktan sonra süreç en çok bu kadar yaşar. Yarıda kalan gönderim sonraki açılışta sürer.
        private static readonly TimeSpan KapanisSiniri = TimeSpan.FromSeconds(20);

        private readonly OtomatikGonderim otomatik;
        private readonly Label otomatikBilgi = Etiket("");
        private readonly CancellationTokenSource acilisIptal = new CancellationTokenSource();
        private Task acilisGonderimi = Task.CompletedTask;
        private bool windowsKapaniyor, yeniSurumBasladi;

        private void OtomatikGonderimeEkle()
        {
            // Gönderim hazırlığı teşhisi veya onarımı durdurmaz.
            try { otomatik.OturumEkle(oturum.LogYolu); }
            catch (Exception hata) { oturum.Kaydet("Günlük otomatik gönderime eklenemedi. " + hata.Message); }
        }

        /// <summary>Önceki açılıştan kalanları gönderir. Rastgele bekleme, birlikte açılan sınıfın isteklerini dağıtır.</summary>
        private void AcilistaGonder()
        {
            var bekleme = TimeSpan.FromSeconds(new Random(Guid.NewGuid().GetHashCode()).Next(10, 90));
            var iptal = acilisIptal.Token;
            acilisGonderimi = Task.Run(async () =>
            {
                try { await Task.Delay(bekleme, iptal); }
                catch (OperationCanceledException) { return; }
                SessizGonder();
            });
        }

        /// <summary>Pencere kapandıktan sonra çağrılır; kullanıcı beklemez.</summary>
        private void KapanistaGonder()
        {
            acilisIptal.Cancel();
            otomatik.Dispose();
            // Yeni sürüm açıldıysa günlüğü o gönderir; bu süreç eski dosyayı tutmasın.
            if (windowsKapaniyor || yeniSurumBasladi) return;
            Task.Run(async () =>
            {
                await acilisGonderimi;
                SessizGonder();
            }).Wait(KapanisSiniri);
        }

        private void SessizGonder()
        {
            // İşaret dosyası durur ve sonraki açılış yeniden dener. Biten günlüğe satır eklenmez.
            try { otomatik.Gonder(); }
            catch (Exception) { }
        }
    }
}
