using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace KartOnar
{
    internal sealed partial class AnaPencere
    {
        private readonly Button guncelle = new Button { AutoSize = true, Visible = false };
        private readonly WindowsGuncellemeOrtami guncellemeOrtami = new WindowsGuncellemeOrtami();
        private SurumBilgisi hedefSurum;

        private async Task SurumDenetle()
        {
            try
            {
                await Task.Run(() => Guncelleme.EskiKopyayiTemizle(guncellemeOrtami.MevcutExeYolu, s => oturum.Kaydet(s)));
                if (IsDisposed || guncellemeOrtami.Cevrimdisi) return;
                using (var sure = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
                {
                    var sonuc = await Task.Run(() => Guncelleme.KontrolEt(guncellemeOrtami, false, sure.Token));
                    if (IsDisposed || !sonuc.GuncellemeVar) return;
                    hedefSurum = sonuc.YeniSurum;
                    guncelle.Text = "Güncelle (" + hedefSurum.Etiket + ")";
                    guncelle.Visible = true;
                }
            }
            catch (Exception hata) { oturum.Kaydet("Güncelleme denetlenemedi. " + hata.Message); }
        }

        private async Task Guncelle()
        {
            if (gonderiliyor || dur != null || destekIslem || !Sor(hedefSurum.Etiket + " kurulsun ve uygulama yeniden başlatılsın mı?")) return;
            dur = new CancellationTokenSource();
            var toplu = hepsi.Enabled;
            OnarDugmeleriniAyarla(false);
            ac.Enabled = kapat.Enabled = bildir.Enabled = hepsi.Enabled = guncelle.Enabled = false;
            ilerleme.Visible = iptal.Enabled = true;
            bilgi.Text = "Güncelleme hazırlanıyor…";
            try
            {
                await Task.Run(() =>
                {
                    oturum.CalismaDiziniHazirla(yazan: true, yeniLogDosyasi: false);
                    var saat = Stopwatch.StartNew();
                    Guncelleme.Uygula(guncellemeOrtami, hedefSurum, true,
                        s => { oturum.Kaydet(s); AdimiGoster(s); },
                        (n, toplam) => IndirmeyiGoster(new IndirmeDurumu(n, toplam ?? -1, saat.Elapsed, false)), dur.Token);
                });
            }
            catch (Exception hata)
            {
                if (IsDisposed) return;
                bilgi.Text = "Güncelleme tamamlanamadı.";
                oturum.Kaydet(bilgi.Text + " " + hata.Message);
                if (!dur.IsCancellationRequested) MessageBox.Show(this, hata.Message, Text);
                return;
            }
            finally
            {
                dur.Dispose();
                dur = null;
                if (!IsDisposed)
                {
                    ilerleme.Visible = iptal.Enabled = false;
                    ilerleme.Style = ProgressBarStyle.Marquee;
                    OnarDugmeleriniAyarla(true);
                    ac.Enabled = kapat.Enabled = bildir.Enabled = guncelle.Enabled = true;
                    hepsi.Enabled = toplu;
                }
            }
            if (!IsDisposed) Close();
        }
    }
}
