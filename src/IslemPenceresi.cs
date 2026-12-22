using System;
using System.Drawing;
using System.Windows.Forms;

namespace KartOnar
{
    internal class IslemPenceresi : Form
    {
        internal readonly FlowLayoutPanel Icerik = Sutun();
        internal readonly Label Baslik;

        internal IslemPenceresi(string ad, Font yazi)
        {
            Text = ad;
            Icon = AnaPencere.UygulamaSimgesi;
            Font = yazi;
            BackColor = Color.White;
            ForeColor = AnaPencere.Mavi;
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = MinimizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            AutoScroll = true;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Icerik.Padding = new Padding(Font.Height);
            Baslik = Vurgu(ad, 17);
            Baslik.Margin = new Padding(4, 4, 4, Font.Height / 2);
            Icerik.Controls.Add(Baslik);
            Controls.Add(Icerik);
            Load += (s, e) => Sinirla();
            DpiChanged += (s, e) => Sinirla();
            SizeChanged += (s, e) =>
            {
                // Ayrıntılar veya QR sonradan açıldığında düğmeler ekran dışında kalmasın.
                if (!Visible || WindowState != FormWindowState.Normal) return;
                var alan = Screen.FromControl(this).WorkingArea;
                Location = new Point(Math.Max(alan.Left, Math.Min(Left, alan.Right - Width)),
                    Math.Max(alan.Top, Math.Min(Top, alan.Bottom - Height)));
            };
        }

        private void Sinirla() => MaximumSize = Screen.FromControl(this).WorkingArea.Size;

        internal Label Vurgu(string metin, float boyut)
        {
            var etiket = AnaPencere.Etiket(metin);
            var yazi = new Font(Font.FontFamily, boyut, FontStyle.Bold);
            etiket.Font = yazi;
            etiket.ForeColor = ForeColor;
            etiket.MaximumSize = new Size(Font.Height * 29, 0);
            etiket.Disposed += (s, e) => yazi.Dispose();
            return etiket;
        }

        internal static FlowLayoutPanel Sutun() => new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false
        };

        internal static Button Dugme(string ad, bool ana = false, DialogResult sonuc = DialogResult.None)
        {
            var dugme = new Button { Text = ad, AutoSize = true, DialogResult = sonuc };
            AnaPencere.Bicim(dugme, ana);
            dugme.Anchor = AnchorStyles.Left;
            return dugme;
        }

        internal void OnayEkle(string islem)
        {
            var vazgec = Dugme("Vazgeç", sonuc: DialogResult.Cancel);
            var devam = Dugme(islem, true, DialogResult.OK);
            var satir = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
            satir.Controls.AddRange(new Control[] { vazgec, devam });
            Icerik.Controls.Add(satir);
            AcceptButton = CancelButton = vazgec;
            Shown += (s, e) => vazgec.Focus();
        }
    }
}
