using System;
using System.Data;

namespace Saobracaj.Mobile
{
    // Dorada mobile 009: otvaranje na zahtevu iz Windows obaveštenja OdsustvoZahtev (kp://odsustvo-zahtev/<ID>).
    public partial class frmSlobodniDani
    {
        private int? trazeniZahtev;

        public frmSlobodniDani(string Korisnik, int zahtevId) : this(Korisnik)
        {
            trazeniZahtev = zahtevId;
        }

        // Red za izbor posle osvežavanja: traženi zahtev (jednom), inače dosadašnji izbor.
        private int? RedZaIzbor()
        {
            int? r = trazeniZahtev ?? tabela.Izabran;
            trazeniZahtev = null;
            return r;
        }

        internal void IzaberiZahtev(int zahtevId)
        {
            trazeniZahtev = zahtevId;
            RefreshDataGrid();
            if (tabela.Izabran != zahtevId)
            {
                tabela.PonistiFiltere();
                tabela.Izaberi(zahtevId);
            }
        }
    }
}
