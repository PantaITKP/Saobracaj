using System;
using System.Collections.Generic;
using System.Linq;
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
            if (ponuda.ID == 0 || izmenjeno) { EkranOP.Poruka(this, "Prvo sačuvajte Lead."); return; }
            PonudaOP p = ponuda;
            // Na štampi umesto naziva artikla stoje nazivi stanica relacije (stanice se čitaju na UI niti, pre učitavanja).
            Dictionary<PonudaStavkaOP, string> relacije = p.Stavke.Where(s => s.Tip == PonudaStavkaOP.Prevoz)
                .ToDictionary(s => s, s => string.Join("-", RelacijaStavke(s).Select(x => x.Naziv)));
            var _ = EkranOP.Ucitaj(this, () => PonudeLargoRepo.Ispis(p, s => relacije.TryGetValue(s, out string r) ? r : null), i => PonudaPredpregled.Prikazi(this, i));
        }

        // Uvek prvo probni upis (poništava se); stvarni upis tek kad je PONUDA_LARGO_UPIS = 1 i korisnik potvrdi.
        private void PrenesiULargo()
        {
            if (ponuda.ID == 0 || izmenjeno) { EkranOP.Poruka(this, "Prvo sačuvajte Lead."); return; }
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
                // Dok upis Tražnje nije proveren (PONUDA_LARGO_TRAZNJA_UPIS = 0, OP_044), stvarni upis je samo Ponuda, bez veze na Tražnju.
                bool saTraznjom = probni.PkStPov > 0 && PonudeLargoRepo.TraznjaOmogucena();
                string pitanje = saTraznjom ? "Upisati Tražnju i Ponudu u Largo?"
                    : "Upisati SAMO PONUDU u Largo? Tražnja se za sada upisuje samo probno (" + PonudeLargoRepo.KljucTraznja + " = 0, OP_044).";
                if (!EkranOP.Potvrdi(this, probni.Tekst + Environment.NewLine + Environment.NewLine + pitanje)) return;
                LargoRezultat r = PonudeLargoRepo.Upisi(p, false);
                upisano = true;
                EkranOP.Poruka(this, r.Tekst + Environment.NewLine + "U Largu se sada vidi: " + (r.PkStPov > 0 ? "Potražnja kupca " + r.PkStPov + " i " : "") + "Ponuda " + r.PonStPon + ".");
            });
            if (uspeh && upisano) { var _ = OtvoriPonudu(ponuda.ID, false); }
        }
    }
}
