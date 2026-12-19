using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Agent.CimProvera.Radionica;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>
    /// v3.6.0 (A12 – D3.9 jezici): jezik rečenice, događaj i najava po jeziku (hu, ro, bg, it, de, tr, pl, sk/cs).
    /// Rečenice hu, de, bg, en sa mađarskim mestom su iz arhive (rezultati arhive na suvo 3.5.0); ro, tr, it, pl, cs, sk u arhivi
    /// nema kao rečenice događaja (arhiva: hu 206, ro 7, de 6, tr 2, bg 1, it/pl/cs/sk 0) – primeri su sastavljeni po obrascu arhive.
    /// </summary>
    [TestClass]
    public class V360JeziciTests
    {
        private static readonly DateTimeOffset Datum = new DateTimeOffset(2026, 12, 14, 9, 0, 0, TimeSpan.FromHours(1));

        private static List<Dogadjaj> D(string telo, string domen = "", DateTimeOffset? datum = null) => IzvlacenjeDogadjaja.Izvuci("Info", telo, datum ?? Datum, domen);
        private static string Opis(List<Dogadjaj> d) => string.Join(" | ", d.Select(x => x.ToString()));

        [TestMethod]
        public void A12_jezik_recenice_po_jeziku()
        {
            // arhiva (hu, de, bg)
            Assert.AreEqual("hu", IzvlacenjeDogadjaja.Jezik("A 46837/13 HER-SAD 79 vonat megérkezett Szabadka állomásra 2026.11.14.-én 12:26"));
            Assert.AreEqual("de", IzvlacenjeDogadjaja.Jezik("Abfahrt, für 02:00 Uhr am 16.11 wäre nicht das Problem."));
            Assert.AreEqual("bg", IzvlacenjeDogadjaja.Jezik("Поради усложнена зимна обстановка влак 48008 престоява в гара Червен бряг."));
            // arhiva: engleska rečenica sa mađarskim mestom (ő) nije mađarski (3.5.0 = hu)
            Assert.AreEqual("en", IzvlacenjeDogadjaja.Jezik("Our train must not be dispatched from Kiskőrös station until it is loaded."));
            // ostali jezici
            Assert.AreEqual("ro", IzvlacenjeDogadjaja.Jezik("Trenul a sosit în stația Stamora Moravița."));
            Assert.AreEqual("tr", IzvlacenjeDogadjaja.Jezik("Tren bugün saat 14:00'te Kapıkule'den hareket etti."));
            Assert.AreEqual("it", IzvlacenjeDogadjaja.Jezik("Il treno è partito da Villa Opicina alle 14:00, arrivo previsto domani."));
            Assert.AreEqual("pl", IzvlacenjeDogadjaja.Jezik("Pociąg odjechał z Gliwic, planowany przyjazd jutro o 10:00."));
            Assert.AreEqual("cs", IzvlacenjeDogadjaja.Jezik("Vlak přijede do Břeclavi zítra v 10:00."));
            Assert.AreEqual("sk", IzvlacenjeDogadjaja.Jezik("Vlak príde do Štúrova zajtra o 10:00, meškanie 2 hodiny."));
            // srpski i hrvatski ostaju sr
            Assert.AreEqual("sr", IzvlacenjeDogadjaja.Jezik("Voz je stigao u Šid u 10:30."));
        }

        [TestMethod]
        public void A12_dogadjaj_po_jeziku()
        {
            var hu = D("A 46837/13 HER-SAD 79 vonat megérkezett Szabadka állomásra 2026.11.14.-én 12:26", "", new DateTimeOffset(2026, 11, 14, 13, 0, 0, TimeSpan.FromHours(1)));
            Assert.IsTrue(hu.Any(x => x.Tip == "DOLAZAK"), "hu: " + Opis(hu));
            Assert.IsTrue(D("Trenul a sosit în stația Stamora Moravița la ora 10:30.").Any(x => x.Tip == "DOLAZAK"), "ro");
            Assert.IsTrue(D("Влак 48008 ще пристигне в Калотина на 15.12 в 14:00.").Any(x => x.Tip == "ETA"), "bg");
            Assert.IsTrue(D("Der Zug hat Verspätung von 3 Stunden.").Any(x => x.Tip == "KASNJENJE"), "de");
            Assert.IsTrue(D("Tren 15.12 saat 14:00'te Kapıkule'den hareket etti.").Any(x => x.Tip == "POLAZAK"), "tr");
            var it = D("Il treno è partito da Villa Opicina alle 14:00. Arrivo previsto a Dimitrovgrad il 16.12 alle 10:00.");
            Assert.IsTrue(it.Any(x => x.Tip == "POLAZAK") && it.Any(x => x.Tip == "ETA"), "it: " + Opis(it));
            Assert.IsTrue(D("Il treno è in ritardo di 3 ore.").Any(x => x.Tip == "KASNJENJE"), "it ritardo");
            var pl = D("Pociąg odjechał z Gliwic 14.12 o 08:00. Planowany przyjazd do Subotica 16.12 o 10:00.");
            Assert.IsTrue(pl.Any(x => x.Tip == "POLAZAK") && pl.Any(x => x.Tip == "ETA"), "pl: " + Opis(pl));
            Assert.IsTrue(D("Pociąg ma opóźnienie 5 godzin.").Any(x => x.Tip == "KASNJENJE"), "pl opóźnienie");
            Assert.IsTrue(D("Vlak přijede do Břeclavi 15.12 v 10:00.").Any(x => x.Tip == "ETA"), "cs");
            Assert.IsTrue(D("Vlak má zpoždění 2 hodiny.").Any(x => x.Tip == "KASNJENJE"), "cs zpoždění");
            Assert.IsTrue(D("Vlak príde do Štúrova 15.12 o 10:00.").Any(x => x.Tip == "ETA"), "sk");
            Assert.IsTrue(D("Vlak prišiel do Štúrova 14.12 o 10:30.").Any(x => x.Tip == "DOLAZAK"), "sk prišiel");
        }

        [TestMethod]
        public void A12_hrvatski_odjel_i_engleski_pride_nisu_dogadjaj()
        {
            // „Odjel prodaje“ (hrvatski potpis) nije češki „odjel“ (otišao); engleski „pride“ nije slovački „príde“
            Assert.IsFalse(D("Srdačan pozdrav, Odjel prodaje i logistike").Any(x => x.Tip == "POLAZAK"));
            Assert.IsFalse(D("We take pride in our service quality.").Any(x => x.Tip == "ETA"));
        }

        [TestMethod]
        public void A12_najava_po_jeziku()
        {
            Assert.IsTrue(NajavaPosla.MozdaNajava("Vonat előjelzés 46837/13"), "hu");
            Assert.IsTrue(NajavaPosla.MozdaNajava("Avizare tren 48008"), "ro");
            Assert.IsTrue(NajavaPosla.MozdaNajava("Zugankündigung HER-SAD 81"), "de");
            Assert.IsTrue(NajavaPosla.MozdaNajava("Tren ihbarı 15.12"), "tr");
            Assert.IsTrue(NajavaPosla.MozdaNajava("Наява на влак 48080"), "bg");
            Assert.IsTrue(NajavaPosla.MozdaNajava("Preavviso treno Villa Opicina - Beograd"), "it");
            Assert.IsTrue(NajavaPosla.MozdaNajava("Awizo pociągu Gliwice - Subotica"), "pl");
            Assert.IsTrue(NajavaPosla.MozdaNajava("Zapowiedź pociągu 12345"), "pl zapowiedź");
            Assert.IsTrue(NajavaPosla.MozdaNajava("Ohlášení vlaku Břeclav - Subotica"), "cs");
            Assert.IsTrue(NajavaPosla.MozdaNajava("Avizácia vlaku Štúrovo"), "sk");
            Assert.IsFalse(NajavaPosla.MozdaNajava("Fattura 123/2026"), "it faktura nije najava");
        }
    }
}
