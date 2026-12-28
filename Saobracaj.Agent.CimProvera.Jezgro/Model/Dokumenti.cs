using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Saobracaj.Agent.CimProvera.Model
{
    /// <summary>Opis polja koji ide u JSON šemu za Claude (description).</summary>
    [AttributeUsage(AttributeTargets.Property | AttributeTargets.Class)]
    internal sealed class OpisAttribute : Attribute
    {
        public string Tekst { get; }
        public string[] Vrednosti { get; set; }
        public OpisAttribute(string tekst) { Tekst = tekst; }
    }

    /// <summary>Polje koje Claude ne popunjava (popunjava ga kod posle čitanja).</summary>
    [AttributeUsage(AttributeTargets.Property)]
    internal sealed class InterniAttribute : Attribute { }

    // ------------------------------------------------------------------------------------------------
    // Pravilo modela: SVA polja su obavezna i nijedno nije null (prazan string, false, prazna lista).
    // Tako JSON šema nema unija tipova. Objekti koji mogu da ne postoje su liste sa 0 ili 1 elementom.
    // ------------------------------------------------------------------------------------------------

    internal static class StatusRubrike
    {
        public const string Popunjeno = "popunjeno";
        public const string Prazno = "prazno";
        public const string Necitljivo = "necitljivo";
        /// <summary>Upisane su samo oznake obrasca/šablona bez vrednosti („Tara: … Netto: … Bruto: …“, „+- - -“).</summary>
        public const string Oznake = "oznake";
    }

    /// <summary>Zajednički deo svake rubrike: da li je popunjena, sirovi tekst i pouzdanost čitanja.</summary>
    internal abstract class Rubrika
    {
        [Opis("popunjeno = nešto je upisano (i ako je pogrešno); prazno = polje je prazno; necitljivo = nešto je upisano, ali ne može pouzdano da se pročita (bledo, odsečeno, rukopis).",
            Vrednosti = new[] { StatusRubrike.Popunjeno, StatusRubrike.Prazno, StatusRubrike.Necitljivo })]
        public string Status { get; set; } = StatusRubrike.Prazno;

        [Opis("Tačno prepisan tekst rubrike, onako kako piše (bez ispravljanja i tumačenja). Prazan string ako je rubrika prazna.")]
        public string Tekst { get; set; } = "";

        [Opis("Pouzdanost čitanja ove rubrike, 0 do 1.")]
        public double Pouzdanost { get; set; } = 1;

        [Newtonsoft.Json.JsonIgnore]
        public bool Popunjena => Status == StatusRubrike.Popunjeno || Status == StatusRubrike.Necitljivo;

        /// <summary>v3.0.1 (2.2): sken – udeo mastila podataka rubrike koji pokrivaju pročitane reči (0–1); -1 = nije mereno (tekst PDF-a, bez šablona).</summary>
        [Interni] public double Pokrivenost { get; set; } = -1;
    }

    internal sealed class TekstRubrika : Rubrika { }

    internal sealed class Strana : Rubrika
    {
        [Opis("Naziv / ime.")] public string Naziv { get; set; } = "";
        [Opis("Poštanska adresa (ulica, broj, poštanski broj, mesto).")] public string Adresa { get; set; } = "";
        [Opis("Šifra zemlje ISO 3166 (dva slova, npr. RS, HU, DE) ako je UPISANA u adresi; prazno ako nije upisana šifra (i ako je upisan pun naziv zemlje).")] public string SifraZemlje { get; set; } = "";
        [Opis("Pun naziv zemlje ako je upisan.")] public string NazivZemlje { get; set; } = "";
        [Opis("Da li postoji potpis ili pečat sa potpisom.")] public bool Potpis { get; set; }
        [Opis("Telefon ili faks ako je upisan.")] public string Telefon { get; set; } = "";
        [Opis("E-mail ako je upisan.")] public string Email { get; set; } = "";
        [Opis("PDV (VAT) broj ako je upisan.")] public string Pdv { get; set; } = "";
    }

    internal sealed class SifraTekst
    {
        [Opis("Šifra (broj) stavke kako je upisana, npr. '10' za šifru 7.10 ili '830' za UN/EDIFACT 1001. Prazno ako stavka nema šifru.")] public string Sifra { get; set; } = "";
        [Opis("Tekst stavke (bez šifre).")] public string Tekst { get; set; } = "";
    }

    internal sealed class ListaRubrika : Rubrika
    {
        [Opis("Pojedinačne stavke rubrike, svaka sa šifrom i tekstom.")] public List<SifraTekst> Stavke { get; set; } = new List<SifraTekst>();
    }

    internal sealed class MestoIsporuke : Rubrika
    {
        [Opis("Naziv uputne stanice.")] public string Stanica { get; set; } = "";
        [Opis("Šifra stanice (DIUM) ako je upisana.")] public string SifraStanice { get; set; } = "";
        [Opis("Zemlja (šifra UIC 920-14, npr. 72, ili naziv).")] public string Zemlja { get; set; } = "";
    }

    internal sealed class Preuzimanje : Rubrika
    {
        [Opis("Mesto / stanica preuzimanja (naziv).")] public string Mesto { get; set; } = "";
        [Opis("Šifra stanice (DIUM) ako je upisana.")] public string SifraStanice { get; set; } = "";
        [Opis("Zemlja (šifra UIC 920-14 ili naziv).")] public string Zemlja { get; set; } = "";
        [Opis("Datum preuzimanja u obliku YYYY-MM-DD ako je upisan (godinu dodaj samo ako je upisana; ako nije, YYYY = 0000). Prazno ako datum NIJE upisan.")] public string Datum { get; set; } = "";
        [Opis("Vreme (čas) preuzimanja, npr. '14' ili '14:30'. Prazno ako nije upisano.")] public string Cas { get; set; } = "";
        /// <summary>Kućice mesec–dan–čas kada datum nije pročitan: prazno (bez mastila) ili necitljivo (ima mastila); prazno = nije provereno.</summary>
        [Interni] public string KuciceStanje { get; set; } = "";
    }

    internal sealed class Mrn
    {
        [Opis("Prefiks tačno kako piše ispred broja: 'E MRN', 'T MRN', 'TS MRN', 'EXS MRN', 'ENS MRN', 'MRN' ili prazno ako stoji samo broj.")] public string Prefiks { get; set; } = "";
        [Opis("MRN broj (18 znakova).")] public string Broj { get; set; } = "";
        [Opis("Kontejner (UTI) ili kola uz koja je MRN naveden, ako je naveden.")] public string Uz { get; set; } = "";
    }

    internal sealed class Uti
    {
        [Opis("Broj UTI/kontejnera, npr. MSCU 123456 7.")] public string Broj { get; set; } = "";
        [Opis("Šifra tipa UTI ako je upisana.")] public string Tip { get; set; } = "";
        [Opis("Dužina UTI ako je upisana.")] public string Duzina { get; set; } = "";
        [Opis("Neto masa sadržaja UTI ako je upisana.")] public string Neto { get; set; } = "";
        [Opis("Tara UTI ako je upisana.")] public string Tara { get; set; } = "";
    }

    internal sealed class NaznacenjeRobe : Rubrika
    {
        [Opis("Opis robe (naziv robe) kako piše.")] public string OpisRobe { get; set; } = "";
        [Opis("UN brojevi opasne robe (samo brojevi, npr. '1203').")] public List<string> UnBrojevi { get; set; } = new List<string>();
        [Opis("RID klase ako su upisane (npr. '3', '2.1').")] public List<string> RidKlase { get; set; } = new List<string>();
        [Opis("Svi MRN brojevi upisani u rubriku 21.")] public List<Mrn> Mrn { get; set; } = new List<Mrn>();
        [Opis("ARC brojevi (akcize) upisani u rubriku 21.")] public List<string> Arc { get; set; } = new List<string>();
        [Opis("Da li su upisane plombe (broj/oznake plombi).")] public bool Plombe { get; set; }
        [Opis("UTI/kontejneri upisani u rubriku 21.")] public List<Uti> Uti { get; set; } = new List<Uti>();
        [Opis("12-cifreni brojevi kola upisani u rubriku 21 (kada su kola predata kao roba).")] public List<string> BrojeviKola { get; set; } = new List<string>();
        [Opis("EWC šifre otpada ako su upisane.")] public List<string> Ewc { get; set; } = new List<string>();
        [Opis("Da li postoji napomena IZVOZ / EXPORT.")] public bool Izvoz { get; set; }
        [Opis("Da li postoji IMDG izjava (pomorski prevoz opasne robe, 5.4.1.6 IMDG).")] public bool ImdgIzjava { get; set; }
        [Opis("Da li postoji napomena da list CIM ima snagu kolskog lista CUV.")] public bool CuvNapomena { get; set; }
        [Opis("Da li rubrika sadrži zaostali tekst šablona / primera koji nije pravi podatak (npr. 'XXXX', 'upisati naziv robe', tekst primera iz obrasca, podaci očigledno iz drugog prevoza).")] public bool ZaostaliTekstSablona { get; set; }
        [Opis("Ako postoji zaostali tekst šablona, koji tačno tekst.")] public string ZaostaliTekst { get; set; } = "";
    }

    internal sealed class Masa : Rubrika
    {
        [Opis("Pojedinačne mase (bruto po NHM šifri / po UTI), kako su upisane, u kg, samo broj (npr. '21500').")] public List<string> Pojedinacne { get; set; } = new List<string>();
        [Opis("Tara (UTI, pribor), u kg, ako je upisana.")] public string Tara { get; set; } = "";
        [Opis("Ukupna masa pošiljke u kg, ako je upisana.")] public string Ukupno { get; set; } = "";
    }

    internal sealed class Iznos : Rubrika
    {
        [Opis("Iznos.")] public string Vrednost { get; set; } = "";
        [Opis("Šifra valute kako je upisana (npr. EUR).")] public string Valuta { get; set; } = "";
    }

    internal sealed class MestoDatum : Rubrika
    {
        [Opis("Mesto ispostavljanja.")] public string Mesto { get; set; } = "";
        [Opis("Datum ispostavljanja YYYY-MM-DD. Prazno ako datum NIJE upisan.")] public string Datum { get; set; } = "";
    }

    internal sealed class OznakaDokumenta : Rubrika
    {
        [Opis("Da li je u polju CIM upisan znak X.")] public bool Cim { get; set; }
        [Opis("Da li je u polju CUV upisan znak X.")] public bool Cuv { get; set; }
    }

    internal sealed class Prevoznik
    {
        [Opis("Šifra preduzeća (4 cifre, lista CIT), npr. 3212.")] public string Sifra { get; set; } = "";
        [Opis("Naziv prevoznika.")] public string Naziv { get; set; } = "";
        [Opis("Deonica (od - do, nazivi ili šifre stanica).")] public string Deonica { get; set; } = "";
        [Opis("Status: '1' uzastopni, '2' izvršni, prazno ako nije upisan.")] public string StatusPrevoznika { get; set; } = "";
    }

    internal sealed class PrevozniciRubrika : Rubrika
    {
        [Opis("Prevoznici upisani u rubriku.")] public List<Prevoznik> Prevoznici { get; set; } = new List<Prevoznik>();
    }

    internal sealed class UgovorniPrevoznik : Rubrika
    {
        [Opis("Šifra preduzeća.")] public string Sifra { get; set; } = "";
        [Opis("Naziv.")] public string Naziv { get; set; } = "";
        [Opis("Adresa.")] public string Adresa { get; set; } = "";
        [Opis("Da li postoji potpis (ne samo pečat).")] public bool Potpis { get; set; }
        [Opis("Da li postoji samo pečat bez potpisa.")] public bool SamoPecat { get; set; }
    }

    internal sealed class Identifikacija : Rubrika
    {
        [Opis("Šifra zemlje (UIC 920-14, npr. 72).")] public string Zemlja { get; set; } = "";
        [Opis("Šifra stanice (DIUM).")] public string Stanica { get; set; } = "";
        [Opis("Šifra preduzeća (4 cifre).")] public string Preduzece { get; set; } = "";
        [Opis("Broj otpravljanja (npr. 12345-6).")] public string Broj { get; set; } = "";
        /// <summary>v2.8.1: sken – cifre r62 niske pouzdanosti (i kada ciljani OCR isečaka kućica daje različite brojeve): proverava čovek.</summary>
        [Interni] public bool NepouzdanoCitanje { get; set; }
        /// <summary>v2.8.4: sken – najmanja pouzdanost grupa cifara r62 (šum oko njih se ne računa); 1 za tekst PDF-a.</summary>
        [Interni] public double PouzdanostCifara { get; set; } = 1;
        /// <summary>v2.8.4: r62 na skenu nije pouzdano pročitana – ne koristi se za odluke (KP tovarni list, ponavljanje, dosije).</summary>
        [Interni] public bool NepouzdanaZaOdluke { get; set; }
        /// <summary>v2.8.1: sken – u rubrici je OCR šum od slova i cifara („jj2“) – razlog za ručnu proveru samo kada neki deo r62 nije pročitan.</summary>
        [Interni] public bool OcrSum { get; set; }
        /// <summary>
        /// v3.0 (e): sken – delovi r62 pročitani sa niskom pouzdanošću (ispod praga za r62, npr. rukom pisan broj otpravljanja „001784“
        /// pročitan kao „007777“): naziv dela → pouzdanost. Ti delovi su nesigurni (ANALIZA.md) i r62 nije siguran ključ.
        /// </summary>
        [Interni] public Dictionary<string, double> NesigurniDelovi { get; set; } = new Dictionary<string, double>();
    }

    /// <summary>Jedan tovarni list CIM ili kolski list CUV (jedan list, ne ceo PDF).</summary>
    internal sealed class CimList
    {
        [Opis("Obrazac: CIM = tovarni list CIM; CUV = kolski list CUV; CIM_KOMBINOVANI = tovarni list CIM za kombinovani saobraćaj.",
            Vrednosti = new[] { "CIM", "CUV", "CIM_KOMBINOVANI" })]
        public string Obrazac { get; set; } = "CIM";

        [Opis("Redni broj lista ako PDF ima više listova (1, 2, …), inače 1.")] public int RedniBroj { get; set; } = 1;
        [Opis("Da li je ovo ispis elektronskog tovarnog lista (ne papirni obrazac).")] public bool ElektronskiIspis { get; set; }
        [Opis("Ako je ispis elektronskog lista: da li na vrhu postoji napomena 'Ispis elektronskog tovarnog lista - GGGG-MM-DD - izdat od strane ...'.")] public bool NapomenaIspisa { get; set; }
        [Opis("Jezici na kojima je list POPUNJEN (upisani podaci, ne odštampani nazivi rubrika): sr, de, fr, en, hu, ro, tr, bg, hr, … Prazna lista ako nema dovoljno teksta za procenu.")] public List<string> JeziciPopunjavanja { get; set; } = new List<string>();
        [Opis("Kvalitet skena: dobar, srednji ili los.", Vrednosti = new[] { "dobar", "srednji", "los" })] public string KvalitetSkena { get; set; } = "dobar";
        [Opis("Da li je na listu navedena pomorska deonica (luka, brod, IMDG).")] public bool PomorskaDeonica { get; set; }
        /// <summary>Šablon obrasca po kom su rubrike pročitane (K-504, K-505, ZS-EUROLOG…).</summary>
        [Interni] public string Sablon { get; set; } = "";
        /// <summary>Okviri rubrika na strani lista (normalizovano 0–1: x0, y0, x1, y1) po poravnatom šablonu – za PDF primer.</summary>
        [Interni] public Dictionary<string, double[]> Okviri { get; set; } = new Dictionary<string, double[]>();
        /// <summary>v2.8.2: kućice šablona na strani (62.1 zemlja, 62.2 stanica, 62.3 preduzeće, 62.4 broj otpravljanja…), normalizovano 0–1.</summary>
        [Interni] public Dictionary<string, double[]> KuciceOkviri { get; set; } = new Dictionary<string, double[]>();
        /// <summary>Strana originalnog priloga na kojoj je list (prva strana lista).</summary>
        [Interni] public int StranaLista { get; set; }
        /// <summary>Ako obrazac nije prepoznat ili poravnanje nije pouzdano: opis (rubrike se tada ne proveravaju – ručna provera).</summary>
        [Interni] public string NeprepoznatObrazac { get; set; } = "";
        /// <summary>v3.8.4 (B3, 7284): redovi sa UN brojem sa spiska kola iz istog PDF-a – samo kada je list jedini u PDF-u; koristi se kada r21 nema UN broj.</summary>
        [Interni] public string RidSpiska { get; set; } = "";
        /// <summary>Tekst zaglavlja strane (gornjih ~9 %): natpisi kao „Nem fuvarlevél / Kein Frachtbrief“ (G12).</summary>
        [Interni] public string Zaglavlje { get; set; } = "";
        /// <summary>Prosečna pouzdanost OCR-a strane lista (0 = tekst iz PDF-a). Ispod 0,75: nalazi o sadržaju su interne napomene (v2.8).</summary>
        [Interni] public double PouzdanostStrane { get; set; }
        /// <summary>v3.2: rubrike čiju je vrednost dao Claude API (sa citatom, posle provere) umesto lokalnog OCR-a.</summary>
        [Interni] public List<string> ApiRubrike { get; set; } = new List<string>();
        /// <summary>v3.2: interne napomene čitanja preko API-ja (neslaganje sa OCR-om, odbijeno čitanje) – INFO-API u izveštaju.</summary>
        [Interni] public List<string> ApiNapomene { get; set; } = new List<string>();
        /// <summary>v3.5.0 (D3.4): rubrike u kojima se OCR i API razlikuju, a oba prolaze proveru (upisan API), ili nijedan ne prolazi – nalazi samo INTERNO.</summary>
        [Interni] public List<string> SporneRubrike { get; set; } = new List<string>();
        /// <summary>v3.2 (odluka 24.11., tačka 3): r25 iz API-ja sa pouzdanošću 0,50–0,80 i bruto = neto + tara – prihvata se tek uz slaganje sa spiskom kola.</summary>
        [Interni] public List<ApiKandidat> ApiKandidati { get; set; } = new List<ApiKandidat>();
        /// <summary>v2.8.1: upisane reči po rubrikama (koordinate na strani, 0–1) – PDF primer precrtava pogrešan deo upisa. v3.0 (0a.5): čuva se u kešu rezultata.</summary>
        public Dictionary<string, List<Citanje.Rec>> ReciRubrika = new Dictionary<string, List<Citanje.Rec>>();
        /// <summary>v2.8.2: štampani natpisi obrasca po rubrikama (npr. „T= / N= / G=“ u r25). v3.0 (0a.5): čuva se u kešu rezultata.</summary>
        public Dictionary<string, List<Citanje.Rec>> NatpisiRubrika = new Dictionary<string, List<Citanje.Rec>>();

        [Opis("Rubrika 1 - Pošiljalac.")] public Strana R1 { get; set; } = new Strana();
        [Opis("Rubrika 4 - Primalac.")] public Strana R4 { get; set; } = new Strana();
        [Opis("Rubrika 7 - Izjave pošiljaoca (šifra 7.x + tekst).")] public ListaRubrika R7 { get; set; } = new ListaRubrika();
        [Opis("Rubrika 8 - Referenca pošiljaoca.")] public TekstRubrika R8 { get; set; } = new TekstRubrika();
        [Opis("Rubrika 9 - Prilozi (šifra UN/EDIFACT 1001 + tekst).")] public ListaRubrika R9 { get; set; } = new ListaRubrika();
        [Opis("Rubrika 10 - Mesto isporuke.")] public MestoIsporuke R10 { get; set; } = new MestoIsporuke();
        [Opis("Rubrika 12 - Šifra stanice koja opslužuje mesto isporuke.")] public TekstRubrika R12 { get; set; } = new TekstRubrika();
        [Opis("Rubrika 13 - Komercijalni uslovi (šifra 1-5 + tekst).")] public ListaRubrika R13 { get; set; } = new ListaRubrika();
        [Opis("Rubrika 14 - Broj korisničkog sporazuma ili tarife.")] public TekstRubrika R14 { get; set; } = new TekstRubrika();
        [Opis("Rubrika 15 - Napomene primaocu (često broj voza).")] public TekstRubrika R15 { get; set; } = new TekstRubrika();
        [Opis("Rubrika 16 - Preuzimanje na prevoz (mesto, datum, čas).")] public Preuzimanje R16 { get; set; } = new Preuzimanje();
        [Opis("Rubrika 18 - Broj kola. Stavke: svaki broj kola ili tekst (npr. 'po spisku kola').")] public ListaRubrika R18 { get; set; } = new ListaRubrika();
        [Opis("Rubrika 19 - Fakturisanje tranzita.")] public TekstRubrika R19 { get; set; } = new TekstRubrika();
        [Opis("Rubrika 20 - Plaćanje troškova (Franko, Incoterms + mesto). Tekst tačno kako piše, uključujući oznaku polja ako je čekirano.")] public TekstRubrika R20 { get; set; } = new TekstRubrika();
        /// <summary>Polje „Franko prevoznina“ u r20: oznaceno / prazno / nesigurno (prazno = nije provereno).</summary>
        [Interni] public string R20Franko { get; set; } = "";
        /// <summary>Polje „Incoterms“ u r20: oznaceno / prazno / nesigurno.</summary>
        [Interni] public string R20Incoterms { get; set; } = "";
        /// <summary>Polje r52 (frankaturni račun) i r58b (pojednostavljeni postupak): oznaceno / prazno / nesigurno.</summary>
        [Interni] public string R52Polje { get; set; } = "";
        [Interni] public string R58bPolje { get; set; } = "";
        /// <summary>v3.0.1 (1.1): sken – mastilo podataka u r58a (pečat/potpis prevoznika), udeo površine; -1 = nije mereno (tekst PDF-a, Word, Excel).</summary>
        [Interni] public double MastiloR58a { get; set; } = -1;
        /// <summary>v3.3.3 (F1): udeo plavog/ljubičastog mastila u r58a (otisak pečata u boji); -1 = nije mereno (crno-bela slika, tekst PDF-a).</summary>
        [Interni] public double BojaR58a { get; set; } = -1;
        /// <summary>v3.3.3 (H): neki primerak ovog lista u istom PDF-u pokazuje KP pošiljku (Srbija u putu) – list se ne proglašava „nije KP“.</summary>
        [Interni] public bool KpUPrimerku { get; set; }
        /// <summary>v3.0.4: pečat ugovornog prevoznika u r58a sa skena – „da“, „ne“, „nesigurno“ („“ = nije sken / nije ocenjeno).</summary>
        [Interni] public string PecatPrevoznika { get; set; } = "";
        /// <summary>v3.0.4: znak na osnovu kog je odlučeno o pečatu (za ANALIZA.md).</summary>
        [Interni] public string PecatZnak { get; set; } = "";
        [Opis("Rubrika 21 - Naznačenje robe.")] public NaznacenjeRobe R21 { get; set; } = new NaznacenjeRobe();
        [Opis("Rubrika 22 - Naročita pošiljka (popunjeno ako je polje označeno).")] public TekstRubrika R22 { get; set; } = new TekstRubrika();
        [Opis("Rubrika 23 - RID (tekst tačno kako piše, npr. 'X').")] public TekstRubrika R23 { get; set; } = new TekstRubrika();
        [Opis("Rubrika 24 - NHM šifre. Stavke: svaka šifra (bez razmaka) u polju Sifra.")] public ListaRubrika R24 { get; set; } = new ListaRubrika();
        [Opis("Rubrika 25 - Masa.")] public Masa R25 { get; set; } = new Masa();
        [Opis("Rubrika 26 - Izjava o vrednosti.")] public Iznos R26 { get; set; } = new Iznos();
        [Opis("Rubrika 27 - Obezbeđenje uredne isporuke.")] public Iznos R27 { get; set; } = new Iznos();
        [Opis("Rubrika 28 - Pouzeće.")] public Iznos R28 { get; set; } = new Iznos();
        [Opis("Rubrika 29 - Mesto i datum ispostavljanja.")] public MestoDatum R29 { get; set; } = new MestoDatum();
        [Opis("Rubrika 30 - Oznaka dokumenta (polja CIM / CUV).")] public OznakaDokumenta R30 { get; set; } = new OznakaDokumenta();
        [Opis("Rubrika 49 - Šifra frankiranja.")] public TekstRubrika R49 { get; set; } = new TekstRubrika();
        [Opis("Rubrika 50 - Stvarni prevozni put.")] public TekstRubrika R50 { get; set; } = new TekstRubrika();
        [Opis("Rubrika 57 - Ostali prevoznici.")] public PrevozniciRubrika R57 { get; set; } = new PrevozniciRubrika();
        [Opis("Rubrika 58a - Ugovorni prevoznik.")] public UgovorniPrevoznik R58a { get; set; } = new UgovorniPrevoznik();
        [Opis("Rubrika 62 - Identifikacija pošiljke.")] public Identifikacija R62 { get; set; } = new Identifikacija();
        [Opis("Rubrika 99 - Carinske napomene (tekst kako piše).")] public TekstRubrika R99 { get; set; } = new TekstRubrika();
    }

    internal sealed class KolaNaSpisku
    {
        [Opis("12-cifreni broj kola (samo cifre).")] public string Broj { get; set; } = "";
        [Opis("UTI/kontejneri na tim kolima.")] public List<string> Uti { get; set; } = new List<string>();
        [Opis("NHM šifra za ta kola ako je upisana.")] public string Nhm { get; set; } = "";
        [Opis("Da li je za ta kola označen RID.")] public bool Rid { get; set; }
        [Opis("MRN brojevi upisani uz ta kola/UTI.")] public List<string> Mrn { get; set; } = new List<string>();
        [Opis("Da li su kola prazna.")] public bool Prazna { get; set; }
        /// <summary>v3.3.2 (C1): K-200 / KOL-65 „TOV“ – kola su natovarena (masa „Težina“ je bruto).</summary>
        [Interni] public bool Natovarena { get; set; }
        /// <summary>v3.3.11 (D1): tovarni list (tmpDokument) sa kog su kola početne teretnice; null = dokument spiska.</summary>
        [Interni] public int? DokumentId { get; set; }
        // v2.9.0: vrednosti po kolima za upis teretnice (tmpTeretnicaStavke); null = kolona nije na spisku ili je prazna
        /// <summary>Redni broj sa spiska (0 = nije upisan).</summary>
        [Interni] public int Rb { get; set; }
        [Interni] public double? TaraKg { get; set; }
        [Interni] public double? NetoKg { get; set; }
        [Interni] public double? BrutoKg { get; set; }
        [Interni] public int? Osovine { get; set; }
        /// <summary>Dužina preko odbojnika u metrima.</summary>
        [Interni] public double? DuzinaM { get; set; }
        /// <summary>Odakle je dužina: „spisak“ ili „istorija“ (poslednja dužina istih kola u dbo.TeretnicaStavke); prazno = nema dužine.</summary>
        [Interni] public string DuzinaIzvor { get; set; } = "";
        /// <summary>Serija / slovna oznaka sa spiska (Sgns, Eanos…), prazno ako nije upisana.</summary>
        [Interni] public string Serija { get; set; } = "";
        /// <summary>Napomena sa spiska za ta kola (kolona napomena/primedba).</summary>
        [Interni] public string Napomena { get; set; } = "";
        /// <summary>Kemler/UN za ta kola („80/1824“), prazno ako nije upisano.</summary>
        [Interni] public string KemlerUn { get; set; } = "";
    }

    /// <summary>v3.2: rubrika iz API-ja koja čeka nezavisnu potvrdu (npr. r25 i spisak kola iz drugog priloga).</summary>
    internal sealed class ApiKandidat
    {
        public string Rubrika { get; set; } = "";
        public string Vrednost { get; set; } = "";
        public string Citat { get; set; } = "";
        public double Pouzdanost { get; set; }
        public int Strana { get; set; }
    }

    /// <summary>Spisak kola (CIT 23 / Prilog 5).</summary>
    internal sealed class SpisakKola
    {
        [Opis("Identifikacija pošiljke na spisku (rubrika 62 na spisku).")] public Identifikacija R62 { get; set; } = new Identifikacija();
        [Opis("Da li je na spisku naveden Kombinovani prevoz / KP / UIC 3212 (zaglavlje ili polje prevoznika).")] public bool KpNaveden { get; set; }
        [Opis("Nazivi i šifre prevoznika upisani na spisku, kako pišu.")] public List<string> Prevoznici { get; set; } = new List<string>();
        [Opis("Da li je na spisku negde označen RID.")] public bool RidOznaka { get; set; }
        [Interni] public List<string> UnBrojevi { get; set; } = new List<string>();
        /// <summary>v3.8.4 (B3, UID 4025 „Kocsijegyzék / Wagenliste“): različiti redovi spiska iz PDF-a sa UN brojem („80, UN 1824 Nátrium-hidroxid oldat, 8, II“).</summary>
        [Interni] public string RidTekst { get; set; } = "";
        [Opis("Datum na spisku YYYY-MM-DD, ako postoji.")] public string Datum { get; set; } = "";
        /// <summary>Na spisku je upisana masa kola (bruto/neto/tara) – r25 tada može da uputi na spisak (R25-MASA).</summary>
        [Interni] public bool MasaUpisana { get; set; }
        /// <summary>v2.8.2: zbir masa sa spiska (kg) po koloni tara / neto / bruto; null kada kolone nema ili nije popunjena.</summary>
        [Interni] public double? TaraKg { get; set; }
        [Interni] public double? NetoKg { get; set; }
        [Interni] public double? BrutoKg { get; set; }
        // v2.9.0: podaci iz zaglavlja spiska (CIT 23 u Excel-u: „Train nr. 256“, „Otpravna stanica | PANČEVO GLAVNA … 72 21001-3“)
        /// <summary>Broj voza sa spiska („256“), prazno ako nije naveden.</summary>
        [Interni] public string BrojVoza { get; set; } = "";
        [Interni] public string OtpravnaTekst { get; set; } = "";
        [Interni] public string UputnaTekst { get; set; } = "";
        /// <summary>NHM iz zaglavlja spiska („1001.00“ → „100100“), prazno ako nije naveden.</summary>
        [Interni] public string NhmZaglavlje { get; set; } = "";
        // v2.9.1: red „Ukupno / Insgesamt / zbir“ sa spiska (kg), dužina voza (m), prelazni put („Subotica br./Kelebia gr.“, „55071126 – Kelebia“)
        [Interni] public double? UkupnoTaraKg { get; set; }
        [Interni] public double? UkupnoNetoKg { get; set; }
        [Interni] public double? UkupnoBrutoKg { get; set; }
        [Interni] public double? DuzinaVozaM { get; set; }
        /// <summary>v3.0.2 (3.7): intermodalni spisak – zbir „Netto“ tovarnih jedinica (čista roba, kg); samo za napomenu i poreklo.</summary>
        [Interni] public double? NetoRobeKg { get; set; }
        /// <summary>v3.0.2 (3.7): kolona „Tara“ tovarnih jedinica nije upisana kao tara kola.</summary>
        [Interni] public bool TaraJedinicaIzostavljena { get; set; }
        [Interni] public string PrelazniPut { get; set; } = "";
        /// <summary>v2.9.1: NHM po tovarnim jedinicama (prikolice/kontejneri na kolima) – intermodalni voz: NHM1 = najčešća grupa po jedinicama.</summary>
        [Interni] public List<string> NhmJedinica { get; set; } = new List<string>();
        /// <summary>v3.3.2 (E1): spisak je teretnica stranog prevoznika (HŽ…) – tekstualni izvor najvišeg prioriteta za teretnicu.</summary>
        [Interni] public bool TeretnicaPrevoznika { get; set; }
        /// <summary>v3.3.2 (A3): brojevi kola sa spiska koji ne prolaze kontrolnu cifru UIC (ne upisuju se u teretnicu – INTERNO).</summary>
        [Interni] public List<string> NeispravniBrojevi { get; set; } = new List<string>();
        /// <summary>
        /// v3.3.3 (A3, UID 1557 red 21 „3355 930 5397-7“): kola sa neispravnom kontrolnom cifrom koja nisu upisana – sa mestom u spisku (Rb) i masama,
        /// da bi kasniji izvor istih kola (CIT 23) na tom mestu mogao da upiše ispravan broj.
        /// </summary>
        [Interni] public List<KolaNaSpisku> IzostavljenaKola { get; set; } = new List<KolaNaSpisku>();
        /// <summary>v3.8.4 (K15, „tih 17 kola treba prepisati“): brojevi kola (12 cifara) iz Excela ili teksta sa neispravnom kontrolnom cifrom – upisuju se kako piše, uz INTERNO.</summary>
        [Interni] public HashSet<string> KakoPise { get; set; } = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>v3.3.3 (B4, B5): spisak sa skena nije potpun (manje kola od poslednjeg RB / red zbira ≠ zbir kolona) – nalazi sa njega su samo INTERNO.</summary>
        [Interni] public bool Nepotpun { get; set; }
        [Interni] public string OpisNepotpunog { get; set; } = "";
        /// <summary>v3.3.3 (B4): očekivan broj kola (poslednji RB u tabeli) i zbir neta iz reda zbira – za proveru posle čitanja strane preko API-ja.</summary>
        [Interni] public int OcekivanoKola { get; set; }
        [Interni] public double? ZbirNetoKg { get; set; }
        /// <summary>v3.3.2 (C1, KOL-65): spisak je KOL-65 / K-200 (interni obrazac KP sa kolima) – prioritet 2 za teretnicu.</summary>
        [Interni] public bool InterniObrazacKp { get; set; }
        [Opis("Kola na spisku.")] public List<KolaNaSpisku> Kola { get; set; } = new List<KolaNaSpisku>();
    }

    /// <summary>Carinski i prateći dokumenti: deklaracije, T1, tabele MRN.</summary>
    internal sealed class CarinskiPodaci
    {
        [Opis("MRN brojevi iz dokumenta.")] public List<string> Mrn { get; set; } = new List<string>();
        [Opis("ARC brojevi iz dokumenta.")] public List<string> Arc { get; set; } = new List<string>();
        [Opis("Parovi MRN - kontejner/kola ako ih dokument navodi.")] public List<Mrn> MrnPoUti { get; set; } = new List<Mrn>();
        /// <summary>Tarifne oznake robe (HS, prvih 6 cifara) iz deklaracije.</summary>
        [Interni] public List<string> Tarife { get; set; } = new List<string>();
        /// <summary>Broj izvozne deklaracije (JCI) i carinarnica, npr. "42072/C1/23309/2026", "CI S. Mitrovica".</summary>
        [Interni] public string BrojDeklaracije { get; set; } = "";
        [Interni] public string Carinarnica { get; set; } = "";
        /// <summary>EWC (indeksni) brojevi otpada iz dozvole, npr. "12 01 01".</summary>
        [Interni] public List<string> Ewc { get; set; } = new List<string>();
        /// <summary>Rok za podnošenje robe (tranzit), dd.MM.yyyy.</summary>
        [Interni] public string Rok { get; set; } = "";
        /// <summary>Polje „Sigurnost“ (bezbednosni podaci) iz tranzitne deklaracije: 0–4, prazno ako nije pročitano.</summary>
        [Interni] public string Sigurnost { get; set; } = "";
    }

    internal sealed class DodatniListPodaci
    {
        [Opis("Da li dodatni list sadrži broj pošiljke.")] public bool BrojPosiljke { get; set; }
        [Opis("Da li dodatni list sadrži datum preuzimanja.")] public bool DatumPreuzimanja { get; set; }
    }

    /// <summary>
    /// CIT 7 – naknadni zahtev (GLV-CIM, Prilog 7; čl. 18 i 19 CIM): podaci pročitani sa obrasca. Polja su prazna kada nisu upisana.
    /// </summary>
    internal sealed class Cit7Zahtev
    {
        /// <summary>Zahtev se odnosi na kolski list CUV (inače tovarni list CIM).</summary>
        public bool Cuv { get; set; }
        public string Posiljalac { get; set; } = "";
        public string Primalac { get; set; } = "";
        /// <summary>Mesto izdavanja (uputna) kako je navedeno u zaglavlju CIT 7 – važeće pre izmene.</summary>
        public string MestoIzdavanja { get; set; } = "";
        /// <summary>Uputna stanica (šifra i zemlja) iz zaglavlja CIT 7, npr. „72 16503-5 Serbia“.</summary>
        public string StanicaIzdavanja { get; set; } = "";
        public string Preuzimanje { get; set; } = "";
        public string Kola { get; set; } = "";
        public List<string> BrojeviKola { get; set; } = new List<string>();
        public string Zemlja { get; set; } = "";
        public string Stanica { get; set; } = "";
        public string Preduzece { get; set; } = "";
        public string Broj { get; set; } = "";
        /// <summary>Označene šifre zahteva (1 zaustaviti, 2 odložiti izdavanje, 3 izdati drugom primaocu, 4 otpremiti u drugo mesto, 5 carinske formalnosti, 6 ostale izmene).</summary>
        public List<int> Sifre { get; set; } = new List<int>();
        /// <summary>Tražene izmene po rubrikama tovarnog lista: („4“, „GRANEXPORT D.O.O., Luka Dunav br.5, 26000 Pančevo, Srbija“).</summary>
        public List<Cit7Izmena> Izmene { get; set; } = new List<Cit7Izmena>();
        public string Napomene { get; set; } = "";
        /// <summary>Označeno „Nije neophodno obavestiti otpravnu carinu“.</summary>
        public bool BezCarine { get; set; }
        /// <summary>Označeno „Odobrenje otpravne carine“.</summary>
        public bool OdobrenjeCarine { get; set; }
        /// <summary>Ko je potpisao zahtev (polje „Potpis pošiljaoca / primaoca“), i mesto/datum.</summary>
        public string Podnosilac { get; set; } = "";
        public string Datum { get; set; } = "";
        /// <summary>Sav upisan tekst obrasca (za referencu pošiljaoca, v2.8.2).</summary>
        public string Tekst { get; set; } = "";
        public string Identifikacija => Regex.Replace(string.Join(" ", new[] { Zemlja, Stanica, Preduzece, Broj }.Where(x => !string.IsNullOrWhiteSpace(x))), @"\s+", " ").Trim();
    }

    internal sealed class Cit7Izmena
    {
        public string Rubrika { get; set; } = "";
        public string Vrednost { get; set; } = "";
    }

    internal static class TipDokumenta
    {
        public const string Cim = "cim";
        public const string Cuv = "cuv";
        public const string SpisakKola = "spisak_kola";
        public const string DodatniList = "dodatni_list";
        public const string IzvoznaDeklaracija = "izvozna_deklaracija";
        public const string TranzitnaDeklaracija = "tranzitna_deklaracija";
        public const string DrugaCarinska = "druga_carinska";
        public const string Eur1 = "eur1";
        public const string UverenjeOPoreklu = "uverenje_o_poreklu";
        public const string Sertifikat = "sertifikat";
        public const string Faktura = "faktura";
        public const string TabelaMrn = "tabela_mrn";
        public const string Ugovor = "ugovor";
        public const string Ponuda = "ponuda";
        public const string Najava = "najava";
        public const string Interni = "interni_kp";
        public const string Poledjina = "poledjina";
        /// <summary>Rešenje o dozvoli za prekogranično kretanje (izvoz) otpada.</summary>
        public const string DozvolaOtpad = "dozvola_otpad";
        /// <summary>Dokument o kretanju otpada (Annex VII / Prilog VII).</summary>
        public const string AnnexVii = "annex_vii";
        public const string IzvestajRadioloski = "izvestaj_radioloski";
        /// <summary>Izveštaj o sastavu voza / tehnički spisak voza (MÁV VTK, Zugvorbereitung, Meldezettel) – nije prateći dokument pošiljke, ne proverava se.</summary>
        public const string SastavVoza = "sastav_voza";
        /// <summary>Kopija ili poleđina tovarnog lista (natpisi rubrika bez naslova obrasca): pripaja se listu, nije prilog za r9.</summary>
        public const string KopijaLista = "kopija_lista";
        /// <summary>CIT 7 – naknadni nalog / izmena ugovora o prevozu: poseban dokument, ne proverava se po rubrikama CIM-a.</summary>
        public const string Cit7 = "cit7";
        /// <summary>v2.8.3: spisak tovarnih jedinica (UTI: kontejneri, poluprikolice – „LKWA 0509677“) bez brojeva kola; ne proverava se.</summary>
        public const string SpisakJedinica = "spisak_jedinica";
        /// <summary>
        /// v3.2.6 (A, UID 1305 „4255_001.pdf“ LKW Walter / INEOS): CMR – drumski tovarni list (Frachtbrief / Lettre de voiture internationale, „Destinataire du CMR“,
        /// Frachtführer). Čuva se kao dokument (u bazi OSTALO), ne proverava se po pravilima CIM-a i nikad ne otvara posao.
        /// </summary>
        public const string Cmr = "cmr";
        /// <summary>
        /// v3.2.7 (D, posao 1795, UID 1060 „Transport instructions.pdf“): uputstvo za prevoz (Transport instructions / Instructions de transport / Transportanweisung /
        /// Uputstvo za prevoz) – i kada je na obrascu CIM/CUV, a bez r62 i brojeva kola. Čuva se kao dokument (u bazi OSTALO), ne otvara posao.
        /// </summary>
        public const string Uputstvo = "uputstvo_za_prevoz";
        /// <summary>v3.8.4 (A2, N113): zahtev za OM broj / odgovor na zahtev (IŽS, opasna roba) – po sadržaju; nikad CIT 23, u bazi OSTALO.</summary>
        public const string ZahtevOm = "zahtev_om";
        /// <summary>v3.8.4 (B1): bezbednosni list (Safety Data Sheet) – naslov i struktura od 16 odeljaka; u bazi OSTALO.</summary>
        public const string Sds = "sds";
        public const string Ostalo = "ostalo";

        public static readonly string[] Sve =
        {
            Cim, Cuv, SpisakKola, DodatniList, IzvoznaDeklaracija, TranzitnaDeklaracija, DrugaCarinska, Eur1, UverenjeOPoreklu,
            Sertifikat, Faktura, TabelaMrn, Ugovor, Ponuda, Najava, Interni, Poledjina, DozvolaOtpad, AnnexVii, IzvestajRadioloski, Ostalo
        };

        public static bool JeTovarniList(string t) => t == Cim || t == Cuv;
        public static bool JeCarinski(string t) => t == IzvoznaDeklaracija || t == TranzitnaDeklaracija || t == DrugaCarinska;
    }

    /// <summary>Jedan prepoznat dokument u prilogu (može da zauzme više strana; jedan PDF može da ima više dokumenata).</summary>
    internal sealed class Dokument
    {
        [Opis("Vrsta dokumenta. cim = tovarni list CIM (i CIM za kombinovani saobraćaj); cuv = kolski list CUV; spisak_kola = spisak kola CIT 23 / wagon list; dodatni_list = dodatni list tovarnog lista; izvozna_deklaracija = izvozna deklaracija / EX / VDD / ECS; tranzitna_deklaracija = T1/T2/TS/NCTS tranzitni prateći dokument; druga_carinska = ostali carinski dokumenti (ENS, uvozna, JCI…); eur1 = EUR.1; uverenje_o_poreklu; sertifikat = fito/veterinarski/analiza/kontrola tovara; faktura; tabela_mrn = tabela MRN po kontejnerima/kolima; ugovor; ponuda; najava = najava prevoza/voza; interni_kp = interni obrasci Kombinovanog prevoza (K-200, KOL-65, teretnica, propratnica); ostalo.",
            Vrednosti = new[] {
                TipDokumenta.Cim, TipDokumenta.Cuv, TipDokumenta.SpisakKola, TipDokumenta.DodatniList, TipDokumenta.IzvoznaDeklaracija,
                TipDokumenta.TranzitnaDeklaracija, TipDokumenta.DrugaCarinska, TipDokumenta.Eur1, TipDokumenta.UverenjeOPoreklu,
                TipDokumenta.Sertifikat, TipDokumenta.Faktura, TipDokumenta.TabelaMrn, TipDokumenta.Ugovor, TipDokumenta.Ponuda,
                TipDokumenta.Najava, TipDokumenta.Interni, TipDokumenta.Ostalo })]
        public string Tip { get; set; } = TipDokumenta.Ostalo;

        [Opis("Strane priloga koje dokument zauzima (1 = prva strana). Za sliku: [1].")] public List<int> Strane { get; set; } = new List<int>();
        [Opis("Kratak opis dokumenta (npr. 'Izvozna deklaracija MRN 26RS…', 'CIM list 3 od 14').")] public string Opis { get; set; } = "";
        [Opis("Za cim/cuv: tačno jedan element sa svim rubrikama. Za ostale vrste: prazna lista.")] public List<CimList> Cim { get; set; } = new List<CimList>();
        [Opis("Za spisak_kola: tačno jedan element. Za ostale: prazna lista.")] public List<SpisakKola> Spisak { get; set; } = new List<SpisakKola>();
        [Opis("Za carinske dokumente i tabela_mrn: tačno jedan element sa MRN/ARC brojevima. Za ostale: prazna lista.")] public List<CarinskiPodaci> Carinski { get; set; } = new List<CarinskiPodaci>();
        [Opis("Za dodatni_list: tačno jedan element. Za ostale: prazna lista.")] public List<DodatniListPodaci> DodatniList { get; set; } = new List<DodatniListPodaci>();

        // --- popunjava kod ---
        [Interni] public string Fajl { get; set; } = "";
        /// <summary>Uslov isporuke iz fakture / deklaracije (npr. "DAP Alesd").</summary>
        [Interni] public string Incoterms { get; set; } = "";
        /// <summary>v2.8.4 (8): prateći dokument iz ranijeg maila iste pošiljke (dosije) – priloženost na celom dosijeu.</summary>
        [Interni] public bool IzDosijea { get; set; }
        [Interni] public string IzMaila { get; set; } = "";
        [Interni] public string Izvor { get; set; } = "claude"; // claude | excel
        /// <summary>v3.3.2 (E2): tekst najave voza partnera (Excel, redovi „natpis | vrednost“) – događaj predaje i dužina voza.</summary>
        [Interni] public string TekstNajave { get; set; } = "";
        /// <summary>v3.5.0 (A4.1/D3.2): tekst strane najave iz PDF-a / Worda – dopunjuje polja koja opis formulara nema (relacija, predaja).</summary>
        [Interni] public string TekstStrane { get; set; } = "";
        /// <summary>v3.3.11 (A5): nedeljni plan šatla (Excel „WEEK PLAN … Week 50/2026“) – vozovi po danu.</summary>
        [Interni] public Prilozi.PlanNedelje Plan { get; set; }
        /// <summary>v3.8.4 (A2): podaci obrasca za OM broj.</summary>
        [Interni] public Prilozi.ObrazacOm Om { get; set; }
        /// <summary>v3.8.4 (B2): podaci bezbednosnog lista.</summary>
        [Interni] public Citanje.SdsPodaci Sds { get; set; }
        /// <summary>Za cit7: pročitan naknadni zahtev (v2.8.1).</summary>
        [Interni] public Cit7Zahtev Cit7 { get; set; }
    }

    /// <summary>Odgovor Claude-a za jedan prilog.</summary>
    internal sealed class RezultatPriloga
    {
        [Opis("Svi dokumenti pronađeni u prilogu, redom po stranama. Svaki CIM/CUV list je poseban dokument.")]
        public List<Dokument> Dokumenti { get; set; } = new List<Dokument>();
        [Opis("Napomena čitača (npr. 'strana 3 je okrenuta naopako', 'strana 5 je prazna'). Prazno ako nema.")]
        public string Napomena { get; set; } = "";

        /// <summary>Strane koje nisu mogle da se pročitaju (sken bez OCR-a, ili liče na CIM obrazac, a nisu pouzdano pročitane).</summary>
        [Interni] public int NeprocitaneStrane { get; set; }
        /// <summary>v3.2: ugao okrenutih strana (broj strane → stepeni u smeru kazaljke) – iscrtavanje iz keša rezultata (analiza, PRIMER) je uspravno.</summary>
        [Interni] public Dictionary<int, int> Uglovi { get; set; } = new Dictionary<int, int>();
        /// <summary>Za log: vrsta svake strane, natpisi po kojima je prepoznata i pouzdanost, npr. "str.6 spisak_kola (spisak kola, CIT-23; 0,90)".</summary>
        [Interni] public List<string> StraneOpis { get; set; } = new List<string>();
        /// <summary>Strane skena sa niskom pouzdanošću OCR-a (ispod 0,75) koje nisu tovarni list: ako u mailu nema tovarnog lista,
        /// to nije dokaz da ga nema – ručna provera (v2.8).</summary>
        [Interni] public List<int> NisaPouzdanost { get; set; } = new List<int>();
        /// <summary>v3.2.4 (F, odluka 26.11.): strane koje liče na obrazac CIM/CUV, a API ih sa ≥ 0,90 i citatom sa strane prepoznaje kao drugi dokument –
        /// ne računaju se kao nepročitane; mail ih vraća na ručnu proveru kada naslov/tekst pominje CIM/CUV ili u mailu postoji tovarni list.</summary>
        [Interni] public List<ApiOdbacenaStrana> ApiOdbacene { get; set; } = new List<ApiOdbacenaStrana>();
        /// <summary>v3.5.0 (D3.1): klasa svake pročitane strane po jedinstvenom klasifikatoru (klasa, ocena, razlozi).</summary>
        [Interni] public List<KlasaStrane> Klase { get; set; } = new List<KlasaStrane>();
    }

    /// <summary>v3.5.0 (D3.1): izlaz jedinstvenog klasifikatora za jednu stranu.</summary>
    internal sealed class KlasaStrane
    {
        public string Fajl { get; set; } = "";
        public int Strana { get; set; }
        public string Klasa { get; set; } = "";
        public double Ocena { get; set; }
        public bool Sigurna { get; set; }
        /// <summary>v3.5.0: znaci su skoro samo za dokumente koji nisu list (i kada klasa među njima nije sigurna).</summary>
        public bool NijeListSigurno { get; set; }
        public List<string> Razlozi { get; set; } = new List<string>();
        public string Opis() => "str. " + Strana + " " + Klasa + " (" + Ocena.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + (Sigurna ? "" : ", nesigurno") + ": " + string.Join(", ", Razlozi) + ")";
    }

    /// <summary>v3.2.4 (F): strana koju je API odbacio kao ne-tovarni list.</summary>
    internal sealed class ApiOdbacenaStrana
    {
        public int Strana { get; set; }
        public string Vrsta { get; set; } = "";
        public string Citat { get; set; } = "";
        public double Pouzdanost { get; set; }
        /// <summary>Napomena „liči na obrazac … ručna provera“ koja se vraća kada uslov ručne provere važi.</summary>
        public string Napomena { get; set; } = "";
        /// <summary>v3.5.0 (D3.1): klasifikator strane (sadržaj + API) – sigurna klasa koja nije tovarni list skida ručnu proveru i kada naslov pominje CIM.</summary>
        public string Klasa { get; set; } = "";
        public bool KlasaSigurna { get; set; }
        /// <summary>„API: nije tovarni list – commercial invoice (0,97), „INVOICE““</summary>
        public string Opis() => "API: nije tovarni list – " + Vrsta + " (" + Pouzdanost.ToString("0.00", System.Globalization.CultureInfo.GetCultureInfo("sr-Latn-RS")) + ")"
                                + (Citat.Length > 0 ? ", „" + (Citat.Length > 80 ? Citat.Substring(0, 79) + "…" : Citat).Replace("\n", " ").Replace("\r", "") + "“" : "");
    }
}
