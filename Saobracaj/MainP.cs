using Saobracaj.Agenti_jobs;
using Saobracaj.Mobile;
using Saobracaj.Pepeo;
using Saobracaj.Servis;

//using Syncfusion.Windows.Forms.Grid.Grouping;
using Syncfusion.Windows.Forms;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Configuration;
using System.Data;
using System.Data.SqlClient;
using System.Drawing;
using System.Text;
using System.Windows.Forms;

namespace Saobracaj
{
    public partial class MainP : Saobracaj.Tema.BaseForm
    {
        string Korisnik = "";
        public bool PravoP;
        public MainP()
        {
            Syncfusion.Licensing.SyncfusionLicenseProvider.RegisterLicense("MzcwMDg5QDMxMzgyZTM0MmUzMFhQSmlDM0M2bGpxcXVtT1VScTg1a0dtVTFLcUZiK0tLRnpvRTYyRFpMc3M9");
            InitializeComponent();
            PrimeniNoviIzgled();
        }

        public MainP(string Logovan, int Lozinka)
        {
            Syncfusion.Licensing.SyncfusionLicenseProvider.RegisterLicense("MzcwMDg5QDMxMzgyZTM0MmUzMFhQSmlDM0M2bGpxcXVtT1VScTg1a0dtVTFLcUZiK0tLRnpvRTYyRFpMc3M9");
            InitializeComponent();
            Korisnik = Logovan;
            PrimeniNoviIzgled();
            PoveziKpServer();
        }

        private void toolStripButton1_Click(object sender, EventArgs e)
        {
            Sifarnici.frmStanice stan = new Sifarnici.frmStanice();
            PravoP = stan.Pravo;
            if (PravoP == true) { OtvoriUnutar(stan); } else { return; }
        }
        private void toolStripButton2_Click(object sender, EventArgs e)
        {
            Sifarnici.frmTrase trase = new Sifarnici.frmTrase();
            PravoP = trase.Pravo;
            if (PravoP == true) { OtvoriUnutar(trase); } else { return; }
        }
        private void toolStripButton3_Click(object sender, EventArgs e)
        {
            Sifarnici.frmPruge prug = new Sifarnici.frmPruge();
            PravoP = prug.Pravo;
            if (PravoP == true) { OtvoriUnutar(prug); } else { return; }
        }
        private void toolStripButton4_Click(object sender, EventArgs e)
        {
            Sifarnici.frmLokomotive lokomotive = new Sifarnici.frmLokomotive();
            PravoP = lokomotive.Pravo;
            if (PravoP == true) { OtvoriUnutar(lokomotive); } else { return; }
        }
        private void toolStripButton5_Click(object sender, EventArgs e)
        {
            Sifarnici.frmSerijeLokomotiva serije = new Sifarnici.frmSerijeLokomotiva();
            PravoP = serije.Pravo;
            if (PravoP == true) { OtvoriUnutar(serije); } else { return; }
        }
        private void toolStripButton6_Click(object sender, EventArgs e)
        {
            Sifarnici.frmStatusVoza statvoz = new Sifarnici.frmStatusVoza();
            PravoP = statvoz.Pravo;
            if (PravoP == true) { OtvoriUnutar(statvoz); } else { return; }
        }
        private void toolStripButton8_Click(object sender, EventArgs e)
        {
            Sifarnici.frmRazlozi raz = new Sifarnici.frmRazlozi();
            PravoP = raz.Pravo;
            if (PravoP == true) { OtvoriUnutar(raz); } else { return; }
        }
        private void toolStripButton7_Click(object sender, EventArgs e)
        {
            Sifarnici.frmTipPrevoza tipP = new Sifarnici.frmTipPrevoza();
            PravoP = tipP.Pravo;
            if (PravoP == true) { OtvoriUnutar(tipP); } else { return; }
        }

        private void toolStripButton9_Click(object sender, EventArgs e)
        {
            Sifarnici.frmNHM nhm = new Sifarnici.frmNHM();
            PravoP = nhm.Pravo;
            if (PravoP == true) { OtvoriUnutar(nhm); } else { return; }
        }
        private void toolStripButton10_Click(object sender, EventArgs e)
        {
            Sifarnici.frmOsoblje osob = new Sifarnici.frmOsoblje();
            PravoP = osob.Pravo;
            if (PravoP == true) { OtvoriUnutar(osob); } else { return; }
        }
        private void toolStripButton11_Click(object sender, EventArgs e)
        {
            Sifarnici.frmPartnerji part = new Sifarnici.frmPartnerji();
            PravoP = part.Pravo;
            if (PravoP == true) { OtvoriUnutar(part); } else { return; }
        }
        private void toolStripButton12_Click(object sender, EventArgs e)
        {
            Sifarnici.frmTipTelegrama ttel = new Sifarnici.frmTipTelegrama();
            PravoP = ttel.Pravo;
            if (PravoP == true) { OtvoriUnutar(ttel); } else { return; }
        }
        private void toolStripButton13_Click(object sender, EventArgs e)
        {
            Sifarnici.frmTelegrami tel = new Sifarnici.frmTelegrami();
            PravoP = tel.Pravo;
            if (PravoP == true) { OtvoriUnutar(tel); } else { return; }
        }
        //Priprema
        private void toolStripButton15_Click(object sender, EventArgs e)
        {
            Dokumenta.frmNajava frmNaj = new Dokumenta.frmNajava(Korisnik, 0);
            PravoP = frmNaj.Pravo;
            if (PravoP == true) { OtvoriUnutar(frmNaj); } else { return; }
        }
        private void toolStripButton16_Click(object sender, EventArgs e)
        {
            Dokumenta.frmNajava frmNaj = new Dokumenta.frmNajava(Korisnik, 1);
            PravoP = frmNaj.Pravo;
            if (PravoP == true) { OtvoriUnutar(frmNaj); } else { return; }
        }
        private void toolStripButton17_Click(object sender, EventArgs e)
        {
            Dokumenta.frmNajava20 naj = new Dokumenta.frmNajava20();
            PravoP = naj.Pravo;
            if (PravoP == true) { OtvoriUnutar(naj); } else { return; }
        }
        private void toolStripButton18_Click(object sender, EventArgs e)
        {
            SyncForm.frmNajavaArhivaAnaliza sNA = new SyncForm.frmNajavaArhivaAnaliza();
            PravoP = sNA.Pravo;
            if (PravoP == true) { OtvoriUnutar(sNA); } else { return; }
        }
        private void toolStripButton14_Click(object sender, EventArgs e)
        {
            SyncForm.frmAnalizaPorudzbina apor = new SyncForm.frmAnalizaPorudzbina();
            PravoP = apor.Pravo;
            if (PravoP == true) { OtvoriUnutar(apor); } else { return; }
        }
        private void toolStripButton19_Click(object sender, EventArgs e)
        {
            Dokumenta.frmTeretnicePregled frmTer = new Dokumenta.frmTeretnicePregled(Korisnik);
            PravoP = frmTer.Pravo;
            if (PravoP == true) { OtvoriUnutar(frmTer); } else { return; }
        }
        private void toolStripButton20_Click(object sender, EventArgs e)
        {
            Dokumenta.frmIskljuceniVagoni iv = new Dokumenta.frmIskljuceniVagoni();
            PravoP = iv.Pravo;
            if (PravoP == true) { OtvoriUnutar(iv); } else { return; }
        }
        private void toolStripButton21_Click(object sender, EventArgs e)
        {
            Dokumenta.frmNajaveBezTeretnice nbt = new Dokumenta.frmNajaveBezTeretnice();
            PravoP = nbt.Pravo;
            if (PravoP == true) { OtvoriUnutar(nbt); } else { return; }
        }
        private void toolStripButton22_Click(object sender, EventArgs e)
        {
            Dokumenta.frmPregledRID prid = new Dokumenta.frmPregledRID();
            PravoP = prid.Pravo;
            if (PravoP == true) { OtvoriUnutar(prid); } else { return; }
        }
        private void toolStripButton23_Click(object sender, EventArgs e)
        {
            Dokumenta.frmRIDPoNajavama rpn = new Dokumenta.frmRIDPoNajavama();
            PravoP = rpn.Pravo;
            if (PravoP == true) { OtvoriUnutar(rpn); } else { return; }
        }
        private void toolStripButton24_Click(object sender, EventArgs e)
        {
            Dokumenta.frmRIDTeretnice fridter = new Dokumenta.frmRIDTeretnice();
            PravoP = fridter.Pravo;
            if (PravoP == true) { OtvoriUnutar(fridter); } else { return; }
        }
        private void toolStripButton25_Click(object sender, EventArgs e)
        {
            Mobile.frmZavrsnaDokumentacija zdok = new Mobile.frmZavrsnaDokumentacija();
            PravoP = zdok.Pravo;
            if (PravoP == true) { OtvoriUnutar(zdok); } else { return; }
        }
        private void toolStripButton28_Click(object sender, EventArgs e)
        {
            Dokumenta.frmPregledRN prn = new Dokumenta.frmPregledRN();
            PravoP = prn.Pravo;
            if (PravoP == true) { OtvoriUnutar(prn); } else { return; }
        }
        private void toolStripButton29_Click(object sender, EventArgs e)
        {
            Dokumenta.frmRadniNalogPregled frmp2 = new Dokumenta.frmRadniNalogPregled();
            PravoP = frmp2.Pravo;
            if (PravoP == true) { OtvoriUnutar(frmp2); } else { return; }
            //Ovde imam duplo
            //  Dokumenta.frmRadniNalogPregled frmRN = new Dokumenta.frmRadniNalogPregled();
            //  frmRN.Show();
        }
        private void toolStripButton30_Click(object sender, EventArgs e)
        {
            Dokumenta.frmRAdniNalogPregledPoLokomotivama rnpl = new Dokumenta.frmRAdniNalogPregledPoLokomotivama();
            PravoP = rnpl.Pravo;
            if (PravoP == true) { OtvoriUnutar(rnpl); } else { return; }
        }
        private void toolStripButton31_Click(object sender, EventArgs e)
        {
            Dokumenta.frmStampaRadnogNaloga srn = new Dokumenta.frmStampaRadnogNaloga();
            PravoP = srn.Pravo;
            if (PravoP == true) { OtvoriUnutar(srn); } else { return; }
        }
        private void toolStripButton33_Click(object sender, EventArgs e)
        {
            Dokumenta.frmRaspustiVagone frv = new Dokumenta.frmRaspustiVagone();
            PravoP = frv.Pravo;
            if (PravoP == true) { OtvoriUnutar(frv); } else { return; }
        }
        private void toolStripButton34_Click(object sender, EventArgs e)
        {
            Dokumenta.frmPronadjiVagon pv = new Dokumenta.frmPronadjiVagon();
            PravoP = pv.Pravo;
            if (PravoP == true) { OtvoriUnutar(pv); } else { return; }
        }
        private void toolStripButton38_Click(object sender, EventArgs e)
        {
            Dokumenta.frmMUPDozvola Dozvola = new Dokumenta.frmMUPDozvola();
            PravoP = Dozvola.Pravo;
            if (PravoP == true) { OtvoriUnutar(Dozvola); } else { return; }
        }

        private void toolStripButton37_Click(object sender, EventArgs e)
        {
            Dokumenta.frmMupMesto mesto = new Dokumenta.frmMupMesto();
            PravoP = mesto.Pravo;
            if (PravoP == true) { OtvoriUnutar(mesto); } else { return; }
        }

        private void toolStripButton35_Click(object sender, EventArgs e)
        {
            Administracija.frmKorisnici kor = new Administracija.frmKorisnici();
            PravoP = kor.Pravo;
            if (PravoP == true) { OtvoriUnutar(kor); } else { return; }
        }

        private void toolStripButton36_Click(object sender, EventArgs e)
        {
            Dokumenta.frmAutomobili autom = new Dokumenta.frmAutomobili();
            PravoP = autom.Pravo;
            if (PravoP == true) { OtvoriUnutar(autom); } else { return; }
        }

        private void toolStripButton39_Click(object sender, EventArgs e)
        {
            Dokumenta.frmRegistator reg = new Dokumenta.frmRegistator();
            PravoP = reg.Pravo;
            if (PravoP == true) { OtvoriUnutar(reg); } else { return; }
        }

        private void toolStripButton40_Click(object sender, EventArgs e)
        {
            Dokumenta.frmRegistratorPregled regpre = new Dokumenta.frmRegistratorPregled();
            PravoP = regpre.Pravo;
            if (PravoP == true) { OtvoriUnutar(regpre); } else { return; }
        }

        private void toolStripButton41_Click(object sender, EventArgs e)
        {
            Servis.frmVrstePopisa vrPopisa = new Servis.frmVrstePopisa();
            PravoP = vrPopisa.Pravo;
            if (PravoP == true) { OtvoriUnutar(vrPopisa); } else { return; }
        }

        private void toolStripButton42_Click(object sender, EventArgs e)
        {
            Servis.frmLokomotivaVrstaPopisa lokvp = new Servis.frmLokomotivaVrstaPopisa();
            PravoP = lokvp.Pravo;
            if (PravoP == true) { OtvoriUnutar(lokvp); } else { return; }
        }

        private void toolStripButton43_Click(object sender, EventArgs e)
        {
            Servis.frmGrupaKvarova gkv = new Servis.frmGrupaKvarova();
            PravoP = gkv.Pravo;
            if (PravoP == true) { OtvoriUnutar(gkv); } else { return; }
        }

        private void toolStripButton44_Click(object sender, EventArgs e)
        {
            Servis.frmKvarovi kv = new Servis.frmKvarovi();
            PravoP = kv.Pravo;
            if (PravoP == true) { OtvoriUnutar(kv); } else { return; }
        }

        private void toolStripButton45_Click(object sender, EventArgs e)
        {
            Servis.frmEvidencijaKvarova pkvar = new Servis.frmEvidencijaKvarova();
            PravoP = pkvar.Pravo;
            if (PravoP == true) { OtvoriUnutar(pkvar); } else { return; }
        }

        private void toolStripButton46_Click(object sender, EventArgs e)
        {
            Servis.frmEvidencijaKvarovaAnaliza evkva = new Servis.frmEvidencijaKvarovaAnaliza();
            PravoP = evkva.Pravo;
            if (PravoP == true) { OtvoriUnutar(evkva); } else { return; }
        }

        private void toolStripButton50_Click(object sender, EventArgs e)
        {
            Administracija.frmSistematizacija sistem = new Administracija.frmSistematizacija();
            PravoP = sistem.Pravo;
            if (PravoP == true) { OtvoriUnutar(sistem); } else { return; }
        }

        private void toolStripButton51_Click(object sender, EventArgs e)
        {
            Administracija.frmSistematizacijaPovezivanje sist = new Administracija.frmSistematizacijaPovezivanje();
            PravoP = sist.Pravo;
            if (PravoP == true) { OtvoriUnutar(sist); } else { return; }
        }

        private void toolStripButton52_Click(object sender, EventArgs e)
        {
            Sifarnici.frmVrsteAktivnosti vrakt = new Sifarnici.frmVrsteAktivnosti();
            if (Korisnik == "admin")
            {
                OtvoriUnutar(vrakt);
            }
            else { MessageBox.Show("Nemate prava za pristup ovoj formi"); return; }
        }

        private void toolStripButton53_Click(object sender, EventArgs e)
        {
            Sifarnici.frmCenaPoRadniku cpr = new Sifarnici.frmCenaPoRadniku();
            if (Korisnik == "admin")
            {
                OtvoriUnutar(cpr);
            }
            else { MessageBox.Show("Nemate prava za pristup ovoj formi"); return; }
        }

        private void toolStripButton54_Click(object sender, EventArgs e)
        {

            Dokumenta.frmPravoAktivnosti pravo = new Dokumenta.frmPravoAktivnosti();
            PravoP = pravo.Pravo;
            if (PravoP == true) { OtvoriUnutar(pravo); } else { return; }
        }

        private void toolStripButton55_Click(object sender, EventArgs e)
        {
            Dokumenta.frmPravoAktivnostiViseRadnika pravovise = new Dokumenta.frmPravoAktivnostiViseRadnika();
            PravoP = pravovise.Pravo;
            if (PravoP == true) { OtvoriUnutar(pravovise); } else { return; }
        }

        private void toolStripButton72_Click(object sender, EventArgs e)
        {
            Dokumenta.frmIzracunZarada fiz = new Dokumenta.frmIzracunZarada();
            PravoP = fiz.Pravo;
            if (PravoP == true) { OtvoriUnutar(fiz); } else { return; }
        }

        private void toolStripButton73_Click(object sender, EventArgs e)
        {
            Dokumenta.frmPlacenoNeplaceno pln = new Dokumenta.frmPlacenoNeplaceno();
            PravoP = pln.Pravo;
            if (PravoP == true) { OtvoriUnutar(pln); } else { return; }
        }

        private void toolStripButton74_Click(object sender, EventArgs e)
        {
            Dokumenta.frmOsnovnaZarada osnzar = new Dokumenta.frmOsnovnaZarada();
            PravoP = osnzar.Pravo;
            if (PravoP == true) { OtvoriUnutar(osnzar); } else { return; }
        }

        private void toolStripButton69_Click(object sender, EventArgs e)
        {
            Dokumenta.frmBrojSmena brsm = new Dokumenta.frmBrojSmena();
            PravoP = brsm.Pravo;
            if (PravoP == true) { OtvoriUnutar(brsm); } else { return; }
        }

        private void toolStripButton57_Click(object sender, EventArgs e)
        {
            Dokumenta.frmEvidencijaGodišnjihOdmora evgo = new Dokumenta.frmEvidencijaGodišnjihOdmora();
            PravoP = evgo.Pravo;
            if (PravoP == true) { OtvoriUnutar(evgo); } else { return; }
        }

        private void toolStripButton60_Click(object sender, EventArgs e)
        {
            Mobile.frmPrijavaSmene prodj = new Mobile.frmPrijavaSmene();
            PravoP = prodj.Pravo;
            if (PravoP == true) { OtvoriUnutar(prodj); } else { return; }
        }

        private void toolStripButton61_Click(object sender, EventArgs e)
        {
            SyncForm.frmPregledMobilni drugi = new SyncForm.frmPregledMobilni();
            PravoP = drugi.Pravo;
            if (PravoP == true) { OtvoriUnutar(drugi); } else { return; }
        }

        private void toolStripButton62_Click(object sender, EventArgs e)
        {
            Servis.frmPrijavaMasinovodje mas = new Servis.frmPrijavaMasinovodje();
            PravoP = mas.Pravo;
            if (PravoP == true) { OtvoriUnutar(mas); } else { return; }
        }

        private void toolStripButton63_Click(object sender, EventArgs e)
        {
            SyncForm.frmPregledMasinovodje novi = new SyncForm.frmPregledMasinovodje();
            PravoP = novi.Pravo;
            if (PravoP == true) { OtvoriUnutar(novi); } else { return; }
        }

        private void toolStripButton48_Click(object sender, EventArgs e)
        {
            Servis.frmNamirenja namir = new Servis.frmNamirenja();
            PravoP = namir.Pravo;
            if (PravoP == true) { OtvoriUnutar(namir); } else { return; }
        }

        private void toolStripButton49_Click(object sender, EventArgs e)
        {
            Servis.frmNamirenjaSumarno namSum = new Servis.frmNamirenjaSumarno();
            PravoP = namSum.Pravo;
            if (PravoP == true) { OtvoriUnutar(namSum); } else { return; }
        }

        private void toolStripButton58_Click(object sender, EventArgs e)
        {
            Mobile.frmAnalizaGO ago = new Mobile.frmAnalizaGO();
            PravoP = ago.Pravo;
            if (PravoP == true) { OtvoriUnutar(ago); } else { return; }
        }

        private void toolStripButton59_Click(object sender, EventArgs e)
        {
            Mobile.frmAnalizaGOSum GoSum = new Mobile.frmAnalizaGOSum();
            PravoP = GoSum.Pravo;
            if (PravoP == true) { OtvoriUnutar(GoSum); } else { return; }
        }

        private void toolStripButton56_Click(object sender, EventArgs e)
        {
            Mobile.frmSlobodniDani slob = new Mobile.frmSlobodniDani(Korisnik);
            PravoP = slob.Pravo;
            if (PravoP == true) { OtvoriUnutar(slob); } else { return; }
        }

        private void toolStripButton77_Click(object sender, EventArgs e)
        {
            Administracija.InsertAdministracije upd = new Administracija.InsertAdministracije();
            upd.UpdateNull();
            MessageBox.Show("Gotovo zatvori");
        }

        private void toolStripButton78_Click(object sender, EventArgs e)
        {
            Dokumenta.frmPutniNaloziPregled fpn = new Dokumenta.frmPutniNaloziPregled();
            PravoP = fpn.Pravo;
            if (PravoP == true) { OtvoriUnutar(fpn); } else { return; }
        }

        private void toolStripButton79_Click(object sender, EventArgs e)
        {
            Dokumenta.frmEvidencijaRAdaNeplaceno nepl = new Dokumenta.frmEvidencijaRAdaNeplaceno();
            PravoP = nepl.Pravo;
            if (PravoP == true) { OtvoriUnutar(nepl); } else { return; }
        }

        private void toolStripButton80_Click(object sender, EventArgs e)
        {
            Dokumenta.frmFinansije novak = new Dokumenta.frmFinansije();
            PravoP = novak.Pravo;
            if (PravoP == true) { OtvoriUnutar(novak); } else { return; }
        }

        private void toolStripButton65_Click(object sender, EventArgs e)
        {
            SyncForm.frmPlanRada planrada = new SyncForm.frmPlanRada();
            PravoP = planrada.Pravo;
            if (PravoP == true) { OtvoriUnutar(planrada); } else { return; }
        }

        private void toolStripButton67_Click(object sender, EventArgs e)
        {
            Dokumenta.frmEvidencijaRada erM = new Dokumenta.frmEvidencijaRada(Korisnik);
            PravoP = erM.Pravo;
            if (PravoP == true) { OtvoriUnutar(erM); } else { return; }
        }

        private void toolStripButton68_Click(object sender, EventArgs e)
        {

            Dokumenta.frmZarade zar = new Dokumenta.frmZarade();
            if (Korisnik == "admin")
            {
                OtvoriUnutar(zar);
            }
            else { MessageBox.Show("Nemate prava za pristup ovoj formi"); return; }
        }
        private void toolStripButton70_Click(object sender, EventArgs e)
        {
            Dokumenta.frmEvidencijaRadaZaglavlje erz = new Dokumenta.frmEvidencijaRadaZaglavlje(Korisnik);
            PravoP = erz.Pravo;
            if (PravoP == true) { OtvoriUnutar(erz); } else { return; }
        }

        private void toolStripButton71_Click(object sender, EventArgs e)
        {
            SyncForm.frmAnalizaAktivnosti aAktiv = new SyncForm.frmAnalizaAktivnosti();
            PravoP = aAktiv.Pravo;
            if (PravoP == true) { OtvoriUnutar(aAktiv); } else { return; }
        }
        private void toolStripButton75_Click(object sender, EventArgs e)
        {
            Dokumenta.frmParametriObracuna parobr = new Dokumenta.frmParametriObracuna();
            PravoP = parobr.Pravo;
            if (PravoP == true) { OtvoriUnutar(parobr); } else { return; }
        }
        private void toolStripButton76_Click(object sender, EventArgs e)
        {
            Dokumenta.frmZarade zar = new Dokumenta.frmZarade();
            if (Korisnik == "admin")
            {
                OtvoriUnutar(zar);
            }
            else { MessageBox.Show("Nemate prava za pristup ovoj formi"); return; }
        }
        private void toolStripButton81_Click(object sender, EventArgs e)
        {
            Tehnologija.frmTehnologija teh = new Tehnologija.frmTehnologija(Korisnik);
            PravoP = teh.Pravo;
            if (PravoP == true) { OtvoriUnutar(teh); } else { return; }
        }
        private void toolStripButton82_Click(object sender, EventArgs e)
        {
            Sifarnici.frmTraseAnaliticki ta = new Sifarnici.frmTraseAnaliticki();
            PravoP = ta.Pravo;
            if (PravoP == true) { OtvoriUnutar(ta); } else { return; }
        }
        private void toolStripButton83_Click(object sender, EventArgs e)
        {
            Tehnologija.frmTehnologijaPregled tehp = new Tehnologija.frmTehnologijaPregled(Korisnik);
            PravoP = tehp.Pravo;
            if (PravoP == true) { OtvoriUnutar(tehp); } else { return; }
        }
        private void toolStripButton84_Click(object sender, EventArgs e)
        {
            Servis.frmPrijavaKvara pkv = new Servis.frmPrijavaKvara();
            PravoP = pkv.Pravo;
            if (PravoP == true) { OtvoriUnutar(pkv); } else { return; }
        }
        private void RibbonPanel_Click(object sender, EventArgs e)
        {
            //  Sifarnici.frmSifarnikKontrolnihGresaka skg = new Sifarnici.frmSifarnikKontrolnihGresaka();
            // skg.Show();
        }
        private void toolStripButton85_Click(object sender, EventArgs e)
        {
            Sifarnici.frmSifarnikKontrolnihGresaka skg = new Sifarnici.frmSifarnikKontrolnihGresaka();
            PravoP = skg.Pravo;
            if (PravoP == true) { OtvoriUnutar(skg); } else { return; }
        }
        private void toolStripButton86_Click(object sender, EventArgs e)
        {
            Dokumenta.frmKontrola kontrola = new Dokumenta.frmKontrola();
            PravoP = kontrola.Pravo;
            if (PravoP == true) { OtvoriUnutar(kontrola); } else { return; }
        }
        private void toolStripButton87_Click(object sender, EventArgs e)
        {
            Sifarnici.frmSifarnikKontrolnihTipovaDokumenta kgtp = new Sifarnici.frmSifarnikKontrolnihTipovaDokumenta();
            PravoP = kgtp.Pravo;
            if (PravoP == true) { OtvoriUnutar(kgtp); } else { return; }
        }
        private void toolStripButton88_Click(object sender, EventArgs e)
        {
            Dokumenta.frmCentralnaTablaRN cen = new Dokumenta.frmCentralnaTablaRN();
            PravoP = cen.Pravo;
            if (PravoP == true) { OtvoriUnutar(cen); } else { return; }
        }
        private void toolStripButton91_Click(object sender, EventArgs e)
        {
            Servis.frmPregledPopisa1 pp = new Servis.frmPregledPopisa1();
            PravoP = pp.Pravo;
            if (PravoP == true) { OtvoriUnutar(pp); } else { return; }
        }
        private void toolStripButton92_Click(object sender, EventArgs e)
        {
            SyncForm.frmPregledPopisa2 ppp = new SyncForm.frmPregledPopisa2();
            PravoP = ppp.Pravo;
            if (PravoP == true) { OtvoriUnutar(ppp); } else { return; }
        }

        private void toolStripButton93_Click(object sender, EventArgs e)
        {
            Dokumenta.frmPredjenaKilometrazaLokomotiva predjKM = new Dokumenta.frmPredjenaKilometrazaLokomotiva();
            PravoP = predjKM.Pravo;
            if (PravoP == true) { OtvoriUnutar(predjKM); } else { return; }
        }

        private void toolStripButton94_Click(object sender, EventArgs e)
        {
            Dokumenta.frmCentralnaTablaCpajal cpajak = new Dokumenta.frmCentralnaTablaCpajal();
            PravoP = cpajak.Pravo;
            if (PravoP == true) { OtvoriUnutar(cpajak); } else { return; }
        }

        private void toolStripButton95_Click(object sender, EventArgs e)
        {
            Servis.frmGrupaKvarovaAuto gka = new Servis.frmGrupaKvarovaAuto();
            PravoP = gka.Pravo;
            if (PravoP == true) { OtvoriUnutar(gka); } else { return; }
        }

        private void toolStripButton96_Click(object sender, EventArgs e)
        {
            Servis.frmKvaroviAuto kvaut = new Servis.frmKvaroviAuto();
            PravoP = kvaut.Pravo;
            if (PravoP == true) { OtvoriUnutar(kvaut); } else { return; }
        }

        private void toolStripButton99_Click(object sender, EventArgs e)
        {
            Dokumenta.frmEvidencijaRadaPromene prom = new Dokumenta.frmEvidencijaRadaPromene();
            PravoP = prom.Pravo;
            if (PravoP == true) { OtvoriUnutar(prom); } else { return; }
        }

        private void toolStripButton100_Click(object sender, EventArgs e)
        {
            Dokumenta.frmBolovanja bol = new Dokumenta.frmBolovanja();
            PravoP = bol.Pravo;
            if (PravoP == true) { OtvoriUnutar(bol); } else { return; }
        }

        private void toolStripButton101_Click(object sender, EventArgs e)
        {
            Dokumenta.frmPrekovremeniRad prekrad = new Dokumenta.frmPrekovremeniRad();
            PravoP = prekrad.Pravo;
            if (PravoP == true) { OtvoriUnutar(prekrad); } else { return; }
        }

        private void toolStripButton103_Click(object sender, EventArgs e)
        {
            Dokumenta.frmObracunFiksni fiksniobr = new Dokumenta.frmObracunFiksni();
            PravoP = fiksniobr.Pravo;
            if (PravoP == true) { OtvoriUnutar(fiksniobr); } else { return; }
        }

        private void toolStripButton104_Click(object sender, EventArgs e)
        {
            Testiranje.Pitanja pitanja = new Testiranje.Pitanja();
            PravoP = pitanja.Pravo;
            if (PravoP == true) { OtvoriUnutar(pitanja); } else { return; }
        }

        private void ToolStripButton105_Click(object sender, EventArgs e)
        {
            Testiranje.frmGenerisanjeTestaKorisnik generisanje = new Testiranje.frmGenerisanjeTestaKorisnik();
            PravoP = generisanje.Pravo;
            if (PravoP == true) { OtvoriUnutar(generisanje); } else { return; }
        }

        private void toolStripButton106_Click(object sender, EventArgs e)
        {
            Testiranje.TestiranjeStampa tesS = new Testiranje.TestiranjeStampa();
            PravoP = tesS.Pravo;
            if (PravoP == true) { OtvoriUnutar(tesS); } else { return; }
        }

        private void toolStripButton107_Click(object sender, EventArgs e)
        {
            Testiranje.Obrasci tes6 = new Testiranje.Obrasci();
            PravoP = tes6.Pravo;
            if (PravoP == true) { OtvoriUnutar(tes6); } else { return; }
        }

        private void toolStripButton108_Click(object sender, EventArgs e)
        {
            Dokumenta.frmAutomobili auto = new Dokumenta.frmAutomobili();
            PravoP = auto.Pravo;
            if (PravoP == true) { OtvoriUnutar(auto); } else { return; }
        }

        private void toolStripButton109_Click(object sender, EventArgs e)
        {
            Dokumenta.frmAutomobiliPregledPrijava prijaveautomobili = new Dokumenta.frmAutomobiliPregledPrijava();
            PravoP = prijaveautomobili.Pravo;
            if (PravoP == true) { OtvoriUnutar(prijaveautomobili); } else { return; }
        }

        private void toolStripButton97_Click(object sender, EventArgs e)
        {
            Dokumenta.frmAutomobiliKvarovi kvarovi = new Dokumenta.frmAutomobiliKvarovi();
            PravoP = kvarovi.Pravo;
            if (PravoP == true) { OtvoriUnutar(kvarovi); } else { return; }
        }

        private void toolStripButton110_Click(object sender, EventArgs e)
        {
            Servis.frmPrijavaKvaraAuto prijavaKvarAuto = new Servis.frmPrijavaKvaraAuto();
            PravoP = prijavaKvarAuto.Pravo;
            if (PravoP == true) { OtvoriUnutar(prijavaKvarAuto); } else { return; }
        }

        private void toolStripButton111_Click(object sender, EventArgs e)
        {
            var s_connection = ConfigurationManager.ConnectionStrings["WindowsFormsApplication1.Properties.Settings.NedraConnectionString"].ConnectionString;
            SqlConnection myConnection = new SqlConnection(s_connection);
            myConnection.Open();
            SqlCommand myCommand = myConnection.CreateCommand();
            myCommand.CommandText = "sp_AzuriranjeOdmora";
            myCommand.CommandType = System.Data.CommandType.StoredProcedure;
            SqlTransaction myTransaction = myConnection.BeginTransaction();
            myCommand.Transaction = myTransaction;
            myCommand.ExecuteNonQuery();
            myConnection.Close();
            MessageBox.Show("Obrada zavrsena");
            /*
                        myConnection.Open();
                        SqlTransaction myTransaction = myConnection.BeginTransaction();
                        myCommand.Transaction = myTransaction;
                        bool error = true;
                        try
                        {
                            myCommand.ExecuteNonQuery();
                            myTransaction.Commit();
                            myTransaction = myConnection.BeginTransaction();
                            myCommand.Transaction = myTransaction;
                        }
            */

        }

        private void toolStripButton112_Click(object sender, EventArgs e)
        {
            Administracija.frmKreirajGrupu kreirajGrupu = new Administracija.frmKreirajGrupu();
            PravoP = kreirajGrupu.Pravo;
            if (PravoP == true) { OtvoriUnutar(kreirajGrupu); } else { return; }
        }

        private void toolStripButton113_Click(object sender, EventArgs e)
        {
            Administracija.frmDodeliGrupu dodeliGrupu = new Administracija.frmDodeliGrupu();
            PravoP = dodeliGrupu.Pravo;
            if (PravoP == true) { OtvoriUnutar(dodeliGrupu); } else { return; }
        }

        private void toolStripButton114_Click(object sender, EventArgs e)
        {
            Administracija.frmForme forme = new Administracija.frmForme();
            PravoP = forme.Pravo;
            if (PravoP == true) { OtvoriUnutar(forme); } else { return; }
        }

        private void toolStripButton115_Click(object sender, EventArgs e)
        {
            Administracija.frmFormePrava formePrava = new Administracija.frmFormePrava();
            PravoP = formePrava.Pravo;
            if (PravoP == true)
            {
                OtvoriUnutar(formePrava);
            }
            else { return; }
        }

        private void toolStripButton26_Click(object sender, EventArgs e)
        {

        }

        private void toolStripButton32_Click(object sender, EventArgs e)
        {
            frmPravljenjeVoza pv = new frmPravljenjeVoza();
            OtvoriUnutar(pv);
        }

        private void toolStripButton64_Click(object sender, EventArgs e)
        {
            frmTokoviDokumentacije tokoviDokumentacije = new frmTokoviDokumentacije();
            OtvoriUnutar(tokoviDokumentacije);
        }

        private void toolStripButton66_Click(object sender, EventArgs e)
        {

        }

        private void toolStripButton47_Click(object sender, EventArgs e)
        {

        }

        private void toolStripButton98_Click(object sender, EventArgs e)
        {

        }

        private void toolStripButton116_Click(object sender, EventArgs e)
        {
            Dokumenta.frmPropratnice propratnice = new Dokumenta.frmPropratnice();
            PravoP = propratnice.Pravo;
            if (PravoP == true)
            {
                OtvoriUnutar(propratnice);
            }
            else { return; }
        }
        private void toolStripButton117_Click(object sender, EventArgs e)
        {
            Administracija.frmPolozenePruge pruge = new Administracija.frmPolozenePruge();
            PravoP = pruge.Pravo;
            if (PravoP == true)
            {
                OtvoriUnutar(pruge);
            }
            else { return; }
        }
        private void toolStripButton118_Click(object sender, EventArgs e)
        {
            Administracija.frmPolozeneLokomotive lokomotive = new Administracija.frmPolozeneLokomotive();
            PravoP = lokomotive.Pravo;
            if (PravoP == true)
            {
                OtvoriUnutar(lokomotive);
            }
            else { return; }
        }

        private void toolStripTabItem2_Click(object sender, EventArgs e)
        {

        }

        private void toolStripButton119_Click(object sender, EventArgs e)
        {
            Dokumenta.frmMailNajava mail = new Dokumenta.frmMailNajava();
            OtvoriUnutar(mail);
        }

        private void toolStripButton120_Click(object sender, EventArgs e)
        {
            Administracija.frmNotifikacije not = new Administracija.frmNotifikacije();
            PravoP = not.Pravo;
            if (PravoP == true)
            {
                OtvoriUnutar(not);
            }
            else { return; }
        }

        private void toolStripButton121_Click(object sender, EventArgs e)
        {
            Servis.frmPlombe pl = new Servis.frmPlombe();
            PravoP = pl.Pravo;
            if (PravoP == true)
            {
                OtvoriUnutar(pl);
            }
            else { return; }
        }

        private void toolStripButton122_Click(object sender, EventArgs e)
        {
            Sifarnici.frmVagoniSerije lok = new Sifarnici.frmVagoniSerije();
            PravoP = lok.Pravo;
            if (PravoP == true)
            {
                OtvoriUnutar(lok);
            }
            else { return; }
        }

        private void toolStripButton123_Click(object sender, EventArgs e)
        {
            Dokumenta.frmPraznici pra = new Dokumenta.frmPraznici();
            OtvoriUnutar(pra);
        }

        private void toolStripButton124_Click(object sender, EventArgs e)
        {
            Dokumenta.frmPrimljeniVozovi pv = new Dokumenta.frmPrimljeniVozovi();
            OtvoriUnutar(pv);
        }

        private void toolStripButton125_Click(object sender, EventArgs e)
        {
            Dokumenta.frmPredatiVozovi predv = new Dokumenta.frmPredatiVozovi();
            OtvoriUnutar(predv);
        }

        private void toolStripButton126_Click(object sender, EventArgs e)
        {
            Dokumenta.frmRAdniNalogPregledServisneUluge rnsu = new Dokumenta.frmRAdniNalogPregledServisneUluge();
            OtvoriUnutar(rnsu);
        }

        private void toolStripButton128_Click(object sender, EventArgs e)
        {
            Dokumenta.frmTipDokumentaRadnika dtrr = new Dokumenta.frmTipDokumentaRadnika();
            OtvoriUnutar(dtrr);
        }

        private void toolStripButton129_Click(object sender, EventArgs e)
        {
            Dokumenta.frmNajavljeniVozovi nv = new Dokumenta.frmNajavljeniVozovi();
            OtvoriUnutar(nv);
        }

        private void toolStripButton102_Click(object sender, EventArgs e)
        {
            Mobile.frmPrijavaSmene2 prs = new Mobile.frmPrijavaSmene2();
            OtvoriUnutar(prs);
        }

        private void toolStripButton130_Click(object sender, EventArgs e)
        {
            Servis.frmAVVNeispravnosti avv = new Servis.frmAVVNeispravnosti();
            OtvoriUnutar(avv);
        }

        private void toolStripButton131_Click(object sender, EventArgs e)
        {
            Saobracaj.Dokumenta.frmPutniList pl = new Dokumenta.frmPutniList();
            OtvoriUnutar(pl);
        }

        private void toolStripButton132_Click(object sender, EventArgs e)
        {
            Mobile.frmZavrsnaDokumentacija zd = new Mobile.frmZavrsnaDokumentacija();
            OtvoriUnutar(zd);
        }

        private void toolStripButton134_Click(object sender, EventArgs e)
        {
            Dokumenta.LocoTrack lc = new Dokumenta.LocoTrack();
            OtvoriUnutar(lc);
        }

        private void toolStripButton133_Click(object sender, EventArgs e)
        {
            MLProd.PonudaML pon = new MLProd.PonudaML();
            OtvoriUnutar(pon);
        }

        private void toolStripButton135_Click(object sender, EventArgs e)
        {
            Saobracaj.Administracija.frmNotifikacije not = new Administracija.frmNotifikacije();
            OtvoriUnutar(not);
        }

        private void toolStripButton136_Click(object sender, EventArgs e)
        {
            LokomotiveTechnodis ltd = new LokomotiveTechnodis();
            OtvoriUnutar(ltd);
        }

        private void toolStripButton137_Click(object sender, EventArgs e)
        {
            PlaniranjeVremena pv = new PlaniranjeVremena();
            OtvoriUnutar(pv);
        }

        private void toolStripButton138_Click(object sender, EventArgs e)
        {
           Planer pv = new Planer();
            OtvoriUnutar(pv);
        }

        private void toolStripButton139_Click(object sender, EventArgs e)
        {
            DispMain disp = new DispMain();
            OtvoriUnutar(disp);
        }

        private void toolStripButton140_Click(object sender, EventArgs e)
        {
           IskoriscenjeTrasa drn = new IskoriscenjeTrasa();  
            OtvoriUnutar(drn);
        }

        // Planiranje
        private void tsbOPNedeljniPlan_Click(object sender, EventArgs e)
        {
            var forma = new Saobracaj.Planiranje.Forme.frmOPNedeljniPlan(Saobracaj.Planiranje.Forme.VrstaPlana.Nedeljni);
            if (forma.Pravo) OtvoriUnutar(forma); else forma.Dispose();
        }

        private void tsbOPOperativniPlan_Click(object sender, EventArgs e)
        {
            var forma = new Saobracaj.Planiranje.Forme.frmOPNedeljniPlan(Saobracaj.Planiranje.Forme.VrstaPlana.Operativni);
            if (forma.Pravo) OtvoriUnutar(forma); else forma.Dispose();
        }

        private void tsbOPNajaveBezPlana_Click(object sender, EventArgs e)
        {
            var forma = new Saobracaj.Planiranje.Forme.frmOPNedeljniPlan(Saobracaj.Planiranje.Forme.VrstaPlana.Nedeljni, samoBezLokomotive: true);
            if (forma.Pravo) OtvoriUnutar(forma); else forma.Dispose();
        }

        private void tsbOPDostupnost_Click(object sender, EventArgs e)
        {
            var forma = new Saobracaj.Planiranje.Forme.frmOPDostupnost();
            if (forma.Pravo) OtvoriUnutar(forma); else forma.Dispose();
        }

        private void tsbOPPonudaOsoblja_Click(object sender, EventArgs e)
        {
            var forma = new Saobracaj.Planiranje.Forme.frmOPPonudaOsoblja();
            if (forma.Pravo) OtvoriUnutar(forma); else forma.Dispose();
        }

        private void tsbOPTokPosla_Click(object sender, EventArgs e)
        {
            var forma = new Saobracaj.Planiranje.Forme.frmOPTokPosla();
            if (forma.Pravo) OtvoriUnutar(forma); else forma.Dispose();
        }

        private void tsbOPAdHoc_Click(object sender, EventArgs e)
        {
            var forma = new Saobracaj.Planiranje.Forme.frmOPTrase(Saobracaj.Planiranje.Forme.TabTrase.AdHoc);
            if (forma.Pravo) OtvoriUnutar(forma); else forma.Dispose();
        }

        private void tsbOPTrase_Click(object sender, EventArgs e)
        {
            var forma = new Saobracaj.Planiranje.Forme.frmOPTrase();
            if (forma.Pravo) OtvoriUnutar(forma); else forma.Dispose();
        }

        private void tsbOPRegistar_Click(object sender, EventArgs e)
        {
            var forma = new Saobracaj.Planiranje.Forme.frmOPRegistar();
            if (forma.Pravo) OtvoriUnutar(forma); else forma.Dispose();
        }

        private void tsbOPStanice_Click(object sender, EventArgs e)
        {
            var forma = new Saobracaj.Planiranje.Forme.frmOPStanice();
            if (forma.Pravo) OtvoriUnutar(forma); else forma.Dispose();
        }

        private void tsbOPLokomotive_Click(object sender, EventArgs e)
        {
            var forma = new Saobracaj.Planiranje.Forme.frmOPLokomotive();
            if (forma.Pravo) OtvoriUnutar(forma); else forma.Dispose();
        }

        // Tablice opterećenja lokomotiva po seriji (OP_076): pregled, samo čitanje.
        private void tsbOPTabliceOpterecenja_Click(object sender, EventArgs e)
        {
            var forma = new Saobracaj.Planiranje.Forme.frmOPTabliceOpterecenja();
            if (forma.Pravo) OtvoriUnutar(forma); else forma.Dispose();
        }

        private void tsbOPOsoblje_Click(object sender, EventArgs e)
        {
            var forma = new Saobracaj.Planiranje.Forme.frmOPOsoblje();
            if (forma.Pravo) OtvoriUnutar(forma); else forma.Dispose();
        }

        private void tsbOPTurnusi_Click(object sender, EventArgs e)
        {
            var forma = new Saobracaj.Planiranje.Forme.frmOPTurnusi();
            if (forma.Pravo) OtvoriUnutar(forma); else forma.Dispose();
        }

        // Krsne slave zaposlenih (OP_068): šifarnik slava i slava radnika; dan slave je neradni dan u turnusu.
        private void tsbOPKrsneSlave_Click(object sender, EventArgs e)
        {
            var forma = new Saobracaj.Planiranje.Forme.frmOPKrsneSlave();
            if (forma.Pravo) OtvoriUnutar(forma); else forma.Dispose();
        }

        private void tsbOPTablicaMasa_Click(object sender, EventArgs e)
        {
            var forma = new Saobracaj.Planiranje.Forme.frmOPTablicaMasa();
            if (forma.Pravo) OtvoriUnutar(forma); else forma.Dispose();
        }

        private void tsbOPParametri_Click(object sender, EventArgs e)
        {
            var forma = new Saobracaj.Planiranje.Forme.frmOPParametri();
            if (forma.Pravo) OtvoriUnutar(forma); else forma.Dispose();
        }

        // Priprema / Porudžbine: poslovi i teretnice koje je agent CimProvera upisao u planiranje.tmp* (test, samo prikaz)
        private void tsbTmpJobs_Click(object sender, EventArgs e)
        {
            var forma = new Saobracaj.Planiranje.Forme.frmTmpJobs();
            if (forma.Pravo) OtvoriUnutar(forma); else forma.Dispose();
        }

        private void tsbTmpTeretnica_Click(object sender, EventArgs e)
        {
            var forma = new Saobracaj.Planiranje.Forme.frmTmpTeretnica();
            if (forma.Pravo) OtvoriUnutar(forma); else forma.Dispose();
        }

        // NT1: kontrola dokumenata za NT (EX, fakture, NT, TCD) – planiranje.tmpNT*
        private void tsbTmpNT_Click(object sender, EventArgs e)
        {
            var forma = new Saobracaj.Planiranje.Forme.frmTmpNT();
            if (forma.Pravo) OtvoriUnutar(forma); else forma.Dispose();
        }
    }
}
