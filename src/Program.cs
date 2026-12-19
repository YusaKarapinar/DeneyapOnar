using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace DeneyapOnar
{
    internal sealed class AnaPencere : Form
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.Run(new AnaPencere());
        }

        private readonly DataGridView liste = new DataGridView
        {
            Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
            AllowUserToDeleteRows = false, RowHeadersVisible = false, MultiSelect = false,
            AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells,
            DefaultCellStyle = new DataGridViewCellStyle { WrapMode = DataGridViewTriState.True }
        };
        private readonly Button kopyala = new Button { Text = "Logu kopyala", AutoSize = true, Enabled = false };
        private readonly Label bilgi = new Label { Text = "Teşhis çalışıyor…", AutoSize = true, Padding = new Padding(6) };
        private string log;

        private AnaPencere()
        {
            Text = "DeneyapOnar • Kurulum teşhisi";
            Font = SystemFonts.MessageBoxFont;
            MinimumSize = new Size(720, 340);
            Size = new Size(900, 420);
            liste.Columns.Add("ad", "Kontrol");
            liste.Columns.Add("durum", "Durum");
            liste.Columns.Add("mesaj", "Açıklama");
            liste.Columns[0].Width = 140;
            liste.Columns[2].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            // DataGridViewButtonCell tek başına devre dışı bırakılamaz.
            liste.Columns.Add("islem", "İşlem");
            liste.CellPainting += (s, e) =>
            {
                if (e.RowIndex < 0 || e.ColumnIndex != 3) return;
                e.PaintBackground(e.ClipBounds, false);
                ButtonRenderer.DrawButton(e.Graphics, Rectangle.Inflate(e.CellBounds, -2, -2),
                    "Onar", Font, false, System.Windows.Forms.VisualStyles.PushButtonState.Disabled);
                e.Handled = true;
            };
            liste.RowTemplate.MinimumHeight = 38;
            var alt = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
            alt.Controls.Add(new Button { Text = "Hepsini onar", Enabled = false, AutoSize = true });
            alt.Controls.Add(kopyala);
            alt.Controls.Add(bilgi);
            Controls.Add(liste);
            Controls.Add(alt);
            kopyala.Click += (s, e) =>
            {
                try { Clipboard.SetText(log); bilgi.Text = "Log kopyalandı."; }
                catch (System.Runtime.InteropServices.ExternalException) { bilgi.Text = "Pano meşgul. Tekrar deneyin."; }
            };
            Shown += async (s, e) =>
            {
                var satirlar = await Task.Run(Teshis);
                if (IsDisposed) return;
                var metin = new StringBuilder().AppendLine(DateTime.Now.ToString("s") + " " + Environment.MachineName);
                foreach (var satir in satirlar)
                {
                    var sonuc = satir.Value;
                    var durum = sonuc.Durum == Durum.Uyari ? "Uyarı" : sonuc.Durum.ToString();
                    var i = liste.Rows.Add(satir.Key, durum, sonuc.Mesaj);
                    liste.Rows[i].DefaultCellStyle.BackColor = sonuc.Durum == Durum.Tamam ? Color.Honeydew
                        : sonuc.Durum == Durum.Hata ? Color.MistyRose : Color.LemonChiffon;
                    metin.AppendLine($"{satir.Key} | {durum} | {sonuc.Mesaj}");
                }
                liste.ClearSelection();
                log = metin.ToString();
                kopyala.Enabled = true;
                try
                {
                    var dizin = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                        "DeneyapOnar", "logs");
                    Directory.CreateDirectory(dizin);
                    File.WriteAllText(Path.Combine(dizin, $"{DateTime.Now:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.log"), log, Encoding.UTF8);
                    bilgi.Text = "Teşhis tamamlandı. Log kaydedildi.";
                }
                catch (Exception hata) { bilgi.Text = "Log yazılamadı."; MessageBox.Show(hata.Message, Text); }
            };
        }

        private static Dictionary<string, Sonuc> Teshis()
        {
            var m = Manifest.Oku();
            var sistem = new WindowsSistem();
            var kontroller = new IKontrol[] {
                new SurucuKontrol(sistem, "CP210x"), new SurucuKontrol(sistem, "CH340"),
                new PortKontrol(sistem, m), new IdeKontrol(sistem, m.Bul("arduino-ide").version),
                new PaketKontrol(sistem, m.Bul("deneyap:esp32")), new PaketKontrol(sistem, m.Bul("arduino:avr"))
            };
            var sonuc = new Dictionary<string, Sonuc>();
            foreach (var kontrol in kontroller)
            {
                try { sonuc.Add(kontrol.Ad, kontrol.Calistir()); }
                catch (Exception hata) { sonuc.Add(kontrol.Ad, new Sonuc(Durum.Uyari, "Okunamadı: " + hata.Message)); }
            }
            return sonuc;
        }
    }
}
