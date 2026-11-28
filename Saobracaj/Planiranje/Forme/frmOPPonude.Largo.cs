using System;
using System.Threading.Tasks;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.Forme
{
    // Predpregled (štampa) ponude i prenos u Largo (SPECIFIKACIJA_PONUDE.md, faza 4).
    public partial class frmOPPonude
    {
        private void Predpregled()
        {
            if (ponuda.ID == 0 || izmenjeno) { EkranOP.Poruka(this, "Prvo sačuvajte predponudu."); return; }
            PonudaOP p = ponuda;
            var _ = EkranOP.Ucitaj(this, () => PonudeLargoRepo.Ispis(p), i => PonudaPredpregled.Prikazi(this, i));
        }

        // Uvek prvo probni upis (poništava se); stvarni upis tek kad je PONUDA_LARGO_UPIS = 1 i korisnik potvrdi.
        private void PrenesiULargo()
        {
            if (ponuda.ID == 0 || izmenjeno) { EkranOP.Poruka(this, "Prvo sačuvajte predponudu."); return; }
            if (ponuda.Status == PonudaOP.Upisana) { EkranOP.Poruka(this, "Ponuda " + ponuda.Broj + " je već upisana u Largo kao " + ponuda.LargoPonStPon + "."); return; }
            if (ponuda.Status != PonudaOP.Spremna)
            {
                EkranOP.Poruka(this, "Ponuda " + ponuda.Broj + " nije SPREMNA (status „" + OpisStatusa(ponuda.Status) + "“). Svaka stavka mora imati artikal i cenu.");
                return;
            }
            PonudaOP p = ponuda;
            bool upisano = false;
            bool uspeh = EkranOP.Izvrsi(this, () =>
            {
                LargoRezultat probni = PonudeLargoRepo.Upisi(p, true);
                if (!PonudeLargoRepo.UpisOmogucen())
                {
                    EkranOP.Poruka(this, probni.Tekst + Environment.NewLine + Environment.NewLine
                        + "Stvarni upis u Largo je isključen (PONUDA_LARGO_UPIS = 0, OP_042). Ovo je bio samo probni upis: u Largu nije ostao nijedan red.");
                    return;
                }
                if (!EkranOP.Potvrdi(this, probni.Tekst + Environment.NewLine + Environment.NewLine + "Upisati ponudu u Largo?")) return;
                LargoRezultat r = PonudeLargoRepo.Upisi(p, false);
                upisano = true;
                EkranOP.Poruka(this, r.Tekst + Environment.NewLine + "Ponuda se sada vidi u Largu: Ponuda [broj] " + r.PonStPon + ".");
            });
            if (uspeh && upisano) { var _ = OtvoriPonudu(ponuda.ID, false); }
        }
    }
}
