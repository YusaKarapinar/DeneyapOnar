using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace KartOnar
{
    internal sealed partial class AnaPencere
    {
        private readonly Button guncelle = new Button { AutoSize = true };
        private readonly WindowsGuncellemeOrtami guncellemeOrtami = new WindowsGuncellemeOrtami();

        private string surumNotlari;

        private async Task SurumDenetle(bool elle = false)
        {
            if (!ekran.DenetimeBasla(elle)) return;
            DurumuUygula();
            GuncellemeKontrolSonucu sonuc = null;
            try
            {
                if (!elle)
                {
                    await Task.Run(() => Guncelleme.EskiKopyayiTemizle(guncellemeOrtami.MevcutExeYolu, s => oturum.Kaydet(s)));
                    if (IsDisposed || guncellemeOrtami.Cevrimdisi) return;
                }
                using (var sure = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
                {
                    sonuc = await Task.Run(() => Guncelleme.KontrolEt(guncellemeOrtami, false, sure.Token));
                    if (sonuc.GuncellemeVar)
                        surumNotlari = await Task.Run(() => NotlariOku(sonuc.YeniSurum, sure.Token));
                }
            }
            catch (Exception hata)
            {
                oturum.Kaydet("Güncelleme denetlenemedi. " + hata.Message);
            }
            finally
            {
                ekran.DenetimiBitir(sonuc);
                if (!IsDisposed) DurumuUygula();
            }
        }

        // Notlar yalnız bilgi verir; alınamaması güncellemeyi engellemez.
        private string NotlariOku(SurumBilgisi hedef, CancellationToken iptal)
        {
            try { return Guncelleme.NotlariGetir(guncellemeOrtami, hedef, iptal); }
            catch (Exception hata)
            {
                oturum.Kaydet("Sürüm notları alınamadı. " + hata.Message);
                return null;
            }
        }

        private async Task Guncelle()
        {
            if (!ekran.Baslat(EkranIslemi.Guncelle, () => Onay(
                ekran.HedefSurum.Etiket + " kurulsun ve uygulama yeniden başlatılsın mı?\n" +
                (surumNotlari == null ? "Sürüm notları alınamadı." : "Bu güncellemeyle gelenler:"),
                "Güncelle", surumNotlari, "Sürüm notları"))) return;
            DurumuUygula();
            bilgi.Text = "Güncelleme hazırlanıyor…";
            try
            {
                await Task.Run(() =>
                {
                    oturum.CalismaDiziniHazirla(yazan: true, yeniLogDosyasi: false);
                    var saat = Stopwatch.StartNew();
                    Guncelleme.Uygula(guncellemeOrtami, ekran.HedefSurum, true,
                        s => { oturum.Kaydet(s); AdimiGoster(s); },
                        (n, toplam) => IndirmeyiGoster(new IndirmeDurumu(n, toplam ?? -1, saat.Elapsed, false)), ekran.Token);
                });
            }
            catch (Exception hata)
            {
                if (IsDisposed) return;
                bilgi.Text = "Güncelleme tamamlanamadı.";
                oturum.Kaydet(bilgi.Text + " " + hata.Message);
                if (!ekran.Token.IsCancellationRequested) MessageBox.Show(this, hata.Message, Text);
                return;
            }
            finally
            {
                ekran.Bitir();
                if (!IsDisposed)
                {
                    ilerleme.Style = ProgressBarStyle.Marquee;
                    DurumuUygula();
                }
            }
            if (!IsDisposed) Close();
        }
    }
}
