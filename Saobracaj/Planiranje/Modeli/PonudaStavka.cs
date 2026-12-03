namespace Saobracaj.Planiranje.Modeli
{
    // Stavka ponude (OP_PonudaStavka): jedna masa jedne relacije ili jedna usluga.
    internal sealed class PonudaStavkaOP
    {
        internal const string Prevoz = "PREVOZ";
        internal const string Usluga = "USLUGA";
        internal const string ArtikalNadjen = "NADJEN";
        internal const string ArtikalNema = "NEMA";
        internal const string ArtikalRucno = "RUCNO";
        // Osnova km za cenu (DORADA_KOMERCIJALNI_KM.md): mrežni (graf) ili komercijalni (DIUM).
        internal const string OsnovMrezni = "MREZNI";
        internal const string OsnovKomercijalni = "KOMERCIJALNI";

        internal int ID;                    // 0 = nova
        internal int RB;
        internal string Tip = Prevoz;
        internal int? Stanica1ID;           // OP_Stanice.ID
        internal int? Stanica2ID;
        internal int? Stanica3ID;
        internal decimal? Km1;              // mrežni km, uvek se upisuje
        internal decimal? Km2;
        internal string KmOsnov = OsnovKomercijalni;
        internal decimal? KmKom1;           // komercijalni km, kad postoji
        internal decimal? KmKom2;
        internal string KmKomIzvor;         // DIUM, MREZA_KOM ili RUCNO
        internal string NHM;
        internal bool JeRID;
        internal int MasaT;
        internal bool? Pravac1Puno;
        internal bool? Pravac2Puno;
        internal int? RazdvojeniPravac;     // razdvojeno puno-prazno (OP_043): stavka je deo za pravac 1 ili 2; null = ceo prevoz
        internal int? CenovnikID;
        internal int? KmZaCenu;
        internal decimal? OsnovnaCena;
        internal decimal? Koeficijent;
        internal decimal? CenaIzracunata;
        internal decimal? CenaRucna;
        internal string RazlogRucne;
        internal string ObjasnjenjeCene;
        internal int? ArtikalSifra;
        internal string ArtikalNaziv;
        internal string ArtikalStatus = ArtikalNema;
        internal string Opis;
        internal int BrojJobova;

        // Samo za prikaz: greška ili upozorenje obračuna i artikla (ne čuva se).
        internal string Upozorenje;

        // Samo za prikaz: oba km sa izvorom (oblačić kolone Km).
        internal string KmOpis;

        // Samo za ekran: broj relacije Leada (stanice, NHM, pravci i bruto jedne relacije); usluge 0. Ne čuva se, pri otvaranju
        // se određuje po stanicama, ruti, NHM-u i pravcima stavki.
        internal int Relacija;

        internal bool Komercijalni
        {
            get { return KmOsnov == OsnovKomercijalni; }
        }

        // Km izabrane osnove po pravcima, za kolonu Km: „277“, „120,0 + 130,0“ ili „nema“.
        internal string KmTekst
        {
            get
            {
                decimal? a = Komercijalni ? KmKom1 : Km1, b = Komercijalni ? KmKom2 : Km2;
                string f = Komercijalni ? "0.#" : "N1";
                if (!a.HasValue && !b.HasValue) return Komercijalni ? "nema" : "";
                return (a.HasValue ? a.Value.ToString(f) : "nema") + (Stanica2ID.HasValue ? " + " + (b.HasValue ? b.Value.ToString(f) : "nema") : "");
            }
        }

        internal decimal? Cena
        {
            get { return CenaRucna ?? CenaIzracunata; }
        }

        // Razdvojena stavka: „pravac 1 puno“ ili „pravac 2 prazno“; null za ceo prevoz.
        internal string OpisRazdvojenog
        {
            get { return RazdvojeniPravac.HasValue ? "pravac " + RazdvojeniPravac + (DeoPun ? " puno" : " prazno") : null; }
        }

        internal bool DeoPun
        {
            get { return RazdvojeniPravac.HasValue && (RazdvojeniPravac == 1 ? Pravac1Puno : Pravac2Puno) == true; }
        }

        internal bool ImaArtikal
        {
            get { return ArtikalStatus != ArtikalNema && ArtikalSifra.HasValue; }
        }

        internal string ArtikalTekst
        {
            get
            {
                if (!ImaArtikal) return "čeka artikal";
                return (ArtikalStatus == ArtikalRucno ? "ručno: " : "nađen: ") + ArtikalSifra + " " + ArtikalNaziv;
            }
        }

        internal PonudaStavkaOP Kopija()
        {
            return (PonudaStavkaOP)MemberwiseClone();
        }
    }
}
