using System;
using System.Threading;

namespace KartOnar
{
    internal enum EkranIslemi { Tara, Onar, Guncelle, Destek, Gonder }

    // Geçişler UI iş parçacığında yapılır. Arka plandan gelen ilerleme
    // bildirimleri işlem kimliğini kuyruğa girerken yakalar.
    internal sealed class EkranKoordinatoru
    {
        private EkranIslemi? islem;
        private volatile CancellationTokenSource dur;
        private volatile object islemKimligi;
        private volatile bool sonucGosteriliyor;
        private bool onayAcik, teshisBitti;
        private DateTime? taramaZamani;
        private bool? elleDenetim;

        public bool Bosta => islem == null;
        private bool IslemBaslayabilir => Bosta && !onayAcik;
        public bool DestekDegisiyor => islem == EkranIslemi.Destek;
        public bool BaglantiKapanabilir => !onayAcik && !DestekDegisiyor;
        public bool GonderEtkin => islem != EkranIslemi.Gonder;
        public bool AnaDugmelerEtkin => !IlerlemeGorunur;
        public bool IlerlemeGorunur => dur != null || DestekDegisiyor;
        public bool HepsiEtkin => teshisBitti && (!IlerlemeGorunur || sonucGosteriliyor);
        public bool IptalEtkin => (islem == EkranIslemi.Onar || islem == EkranIslemi.Guncelle) && !Token.IsCancellationRequested;
        public CancellationToken Token => dur?.Token ?? CancellationToken.None;

        public bool OnarimGunlugu { get; private set; }
        public bool GunluguSurdur { get; private set; }

        public bool Baslat(EkranIslemi yeni, Func<bool> onay = null, bool aygitTaramasi = false,
            string logYolu = null, string paylasilanYol = null, LogSonucu sonLog = null)
        {
            if (!IslemBaslayabilir) return false;
            // Onay sırasında gelen yeni aygıt bildirimini sakla.
            if (yeni == EkranIslemi.Tara || yeni == EkranIslemi.Onar) taramaZamani = null;
            if (onay != null && !Onayla(onay)) return false;
            if (yeni == EkranIslemi.Tara || yeni == EkranIslemi.Onar)
            {
                bool paylasildi = logYolu != null && logYolu == paylasilanYol && sonLog != null;
                GunluguSurdur = yeni == EkranIslemi.Tara && aygitTaramasi && OnarimGunlugu && !paylasildi;
                OnarimGunlugu = yeni == EkranIslemi.Onar || GunluguSurdur;
            }
            islem = yeni;
            islemKimligi = new object();
            if (yeni == EkranIslemi.Tara || yeni == EkranIslemi.Onar || yeni == EkranIslemi.Guncelle) dur = new CancellationTokenSource();
            return true;
        }

        public bool Onayla(Func<bool> sor)
        {
            if (onayAcik) return false;
            onayAcik = true;
            try { return sor(); }
            finally { onayAcik = false; }
        }

        public void IptalEt() => dur?.Cancel();

        public bool KapatmayiDene()
        {
            IptalEt();
            return Bosta;
        }

        public void TeshisSonucunuGoster()
        {
            sonucGosteriliyor = true;
            teshisBitti = true;
        }

        public void Bitir()
        {
            var eski = dur;
            dur = null;
            eski?.Dispose();
            sonucGosteriliyor = false;
            islemKimligi = null;
            islem = null;
        }

        public Action Ilerleme(Action goster)
        {
            var kimlik = sonucGosteriliyor ? null : islemKimligi;
            return () =>
            {
                if (!sonucGosteriliyor && kimlik != null && ReferenceEquals(kimlik, islemKimligi) && !Token.IsCancellationRequested)
                    goster();
            };
        }

        public void AygitDegisti(DateTime simdi) => taramaZamani = simdi.AddSeconds(2);

        public bool TaramaGerekiyor(DateTime simdi, bool pencereEtkin)
        {
            if (!pencereEtkin || !IslemBaslayabilir || taramaZamani == null || taramaZamani > simdi) return false;
            taramaZamani = null;
            return true;
        }

        // Açılış denetimi ilk taramayla birlikte çalışabilir.
        public bool GuncelleEtkin => !elleDenetim.HasValue && Bosta;
        public string GuncelleMetni { get; private set; } = "Güncellemeleri denetle";
        public SurumBilgisi HedefSurum { get; private set; }

        public bool DenetimeBasla(bool elle)
        {
            if (elleDenetim.HasValue) return false;
            elleDenetim = elle;
            if (elle) GuncelleMetni = "Denetleniyor…";
            return true;
        }

        public void DenetimiBitir(GuncellemeKontrolSonucu sonuc)
        {
            bool elle = elleDenetim == true;
            elleDenetim = null;
            if (!elle && sonuc?.GuncellemeVar != true) return;
            if (sonuc == null) { GuncelleMetni = "Denetlenemedi"; return; }
            HedefSurum = sonuc.YeniSurum;
            GuncelleMetni = sonuc.GuncellemeVar ? "Güncelle (" + HedefSurum.Etiket + ")" : "Güncel (" + sonuc.MevcutSurum + ")";
        }
    }
}
