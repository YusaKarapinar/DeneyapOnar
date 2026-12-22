using System;
using System.Drawing;
using System.Windows.Forms;

namespace KartOnar
{
    internal sealed partial class AnaPencere
    {
        private readonly Button numaraDugmesi = new Button { AutoSize = true };
        private AtolyeBilgisi atolye = AtolyeBilgisi.Bos;

        private void AtolyeyiGoster(AtolyeBilgisi yeni)
        {
            atolye = yeni;
            numaraDugmesi.Text = atolye.PcMetni ?? "Numara gir";
            numaraDugmesi.AccessibleName = atolye.Numara == null
                ? "Atölye numarasını gir" : "Atölye numarası " + atolye.PcMetni + ", değiştir";
        }

        private void NumarayiDegistir()
        {
            if (oturum.LogYolu == null)
            {
                MessageBox.Show(this, "Güvenli çalışma dizini hazır değil. Yeniden tarayıp tekrar dene.", Text);
                return;
            }
            int? numara = null;
            if (!ekran.Onayla(() => (numara = NumaraSor()) != null)) return;
            try
            {
                AtolyeyiGoster(WindowsAtolye.Dosya.NumaraYaz(numara.Value));
                DestekGoster();
            }
            catch (Exception hata) { MessageBox.Show(this, "Numara kaydedilemedi. " + hata.Message, Text); }
        }

        private int? NumaraSor()
        {
            using (var pencere = new IslemPenceresi("Atölye numarası", Font))
            {
                int? sonuc = null;
                var aciklama = Etiket("Bilgisayarın üstündeki etikette yazan numarayı gir (1–999)." +
                    (uzakDestek.Durum?.Acik == true
                        ? " Uzak destek açık. Eğitmen yeni numarayı, destek kapatılıp yeniden açılınca görür." : ""));
                var kutu = new TextBox
                {
                    MaxLength = 3,
                    Width = Font.Height * 5,
                    Text = atolye.Numara?.ToString() ?? "",
                    AccessibleName = "Atölye numarası, 1 ile 999 arası"
                };
                var uyari = Etiket("");
                uyari.ForeColor = Color.Firebrick;
                aciklama.MaximumSize = uyari.MaximumSize = new Size(Font.Height * 20, 0);
                var vazgec = IslemPenceresi.Dugme("Vazgeç", sonuc: DialogResult.Cancel);
                var kaydet = IslemPenceresi.Dugme("Kaydet", true);
                kaydet.Click += (s, e) =>
                {
                    sonuc = AtolyeBilgisi.NumaraCoz(kutu.Text);
                    if (sonuc != null) { pencere.DialogResult = DialogResult.OK; return; }
                    uyari.Text = kutu.AccessibleDescription = "1 ile 999 arasında bir sayı yaz.";
                    kutu.Focus();
                    kutu.SelectAll();
                };
                var dugmeler = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
                dugmeler.Controls.AddRange(new Control[] { vazgec, kaydet });
                pencere.Icerik.Controls.AddRange(new Control[] { aciklama, kutu, uyari, dugmeler });
                pencere.AcceptButton = kaydet;
                pencere.CancelButton = vazgec;
                pencere.Shown += (s, e) => { kutu.Focus(); kutu.SelectAll(); };
                return pencere.ShowDialog(this) == DialogResult.OK ? sonuc : null;
            }
        }
    }
}
