using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace Saobracaj.Planiranje.Kontrole
{
    // Objekat koji JavaScript mape plana zove kao window.external (public i van internal klase, kao MostMape).
    [ComVisible(true)]
    public sealed class MostMapePlana
    {
        private readonly KontrolaMapePlana mapa;

        internal MostMapePlana(KontrolaMapePlana mapa) { this.mapa = mapa; }

        public void Klik(int indeks) { mapa.JsKlik(indeks); }
    }

    // Deo putovanja na mapi: veze mreže jedne trase (ili bez trase) jednog zadatka.
    internal sealed class DeoNaMapi
    {
        internal int Indeks;
        internal List<int> Veze = new List<int>();
        internal string Boja;
        internal bool Rezi, BezTrase;
        internal string Natpis, Opis;
    }

    // Deonica zatvorena telegramom u periodu plana.
    internal sealed class ZatvorPlanaNaMapi
    {
        internal int VezaID;
        internal bool Ceo;
        internal string Opis;
    }

    internal sealed class ZnakNaMapi
    {
        internal double Lat, Lon;
        internal List<KeyValuePair<string, string>> Brojevi = new List<KeyValuePair<string, string>>();   // boja lokomotive, redni brojevi
        internal string Opis;
    }

    internal sealed class LokNaMapi
    {
        internal double Lat, Lon;
        internal string Naziv, Boja, Opis;
    }

    // Službeni automobili u jednoj stanici i drumska vožnja osoblja (prava isprekidana linija između stanica).
    internal sealed class AutoNaMapi
    {
        internal double Lat, Lon;
        internal string Naziv, Opis;
    }

    internal sealed class VoznjaNaMapi
    {
        internal List<double[]> Tacke = new List<double[]>();
        internal string Boja, Opis;
    }

    // Mapa plana (Leaflet u WebBrowser-u, IE11): bleda mreža, putovanja u boji lokomotive, reži isprekidano, deo bez trase crveno.
    // Kontrola ne čita bazu; forma joj daje mrežu i delove koje treba nacrtati.
    internal sealed class KontrolaMapePlana : Panel
    {
        internal const string BojaBezTrase = "#D7261E", BojaZatvora = "#111111", BojaKoloseka = "#E08A00";
        private readonly WebBrowser web = new WebBrowser { Dock = DockStyle.Fill, ScriptErrorsSuppressed = true };
        private object[] crtez;
        private string istaknuto = "";

        internal bool Ucitana { get; private set; }
        internal event Action<int> KliknutDeo;

        internal KontrolaMapePlana()
        {
            Controls.Add(web);
            web.DocumentCompleted += (s, e) => { if (crtez != null) { Pozovi("crtaj", crtez); Pozovi("istakni", istaknuto, 0); } };
        }

        internal void JsKlik(int indeks) { if (KliknutDeo != null) BeginInvoke(new Action(() => KliknutDeo(indeks))); }

        internal void Prikazi(DataTable veze)
        {
            Ucitana = true;
            web.ObjectForScripting = new MostMapePlana(this);
            web.DocumentText = Html(veze);
        }

        // natpisi: trase i ad hoc natpisi se vide i na malom zumu (kad je izabrana jedna lokomotiva ili posao).
        internal void Crtaj(IEnumerable<DeoNaMapi> delovi, IEnumerable<ZnakNaMapi> znakovi, IEnumerable<LokNaMapi> lokomotive, IEnumerable<ZatvorPlanaNaMapi> zatvori, bool natpisi, bool zumiraj, IEnumerable<AutoNaMapi> automobili = null, IEnumerable<VoznjaNaMapi> voznje = null)
        {
            crtez = new object[]
            {
                Json(delovi.Select(d => new { i = d.Indeks, v = d.Veze, b = d.BezTrase ? BojaBezTrase : d.Boja, r = d.Rezi ? 1 : 0, x = d.BezTrase ? 1 : 0, n = Tekst(d.Natpis), t = Tekst(d.Opis) })),
                Json(znakovi.Select(z => new { a = z.Lat, o = z.Lon, k = z.Brojevi.Select(q => new { b = q.Key, n = q.Value }), t = Tekst(z.Opis) })),
                Json(lokomotive.Select(l => new { a = l.Lat, o = l.Lon, n = Tekst(l.Naziv), b = l.Boja, t = Tekst(l.Opis) })),
                Json(zatvori.Select(z => new { v = z.VezaID, c = z.Ceo ? 1 : 0, t = Tekst(z.Opis) })),
                natpisi ? 1 : 0, zumiraj ? 1 : 0,
                Json((automobili ?? new AutoNaMapi[0]).Select(a => new { a = a.Lat, o = a.Lon, n = Tekst(a.Naziv), t = Tekst(a.Opis) })),
                Json((voznje ?? new VoznjaNaMapi[0]).Select(v => new { p = v.Tacke, b = v.Boja, t = Tekst(v.Opis) }))
            };
            istaknuto = "";
            Pozovi("crtaj", crtez);
        }

        internal void Istakni(IEnumerable<int> indeksi, bool zumiraj)
        {
            istaknuto = string.Join(",", indeksi);
            Pozovi("istakni", istaknuto, zumiraj ? 1 : 0);
        }

        // Kad mapa dobije pravu veličinu (prvi prikaz taba, promena podele), Leaflet mora ponovo da je izmeri.
        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (Ucitana) Pozovi("velicina");
        }

        private void Pozovi(string funkcija, params object[] argumenti)
        {
            if (!Ucitana || web.Document == null) return;
            // Dok se stranica učitava funkcije još nema; DocumentCompleted crta ponovo.
            try { web.Document.InvokeScript(funkcija, argumenti); }
            catch (Exception) { }
        }

        private static string Json(object o) { return Newtonsoft.Json.JsonConvert.SerializeObject(o); }

        private static string Tekst(string s) { return (s ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace("\n", "<br>"); }

        private static string JsTekst(object o) { return Convert.ToString(o).Trim().Replace("\\", "\\\\").Replace("'", "\\'").Replace("<", "&lt;"); }

        private static string Tacke(DataRow r)
        {
            var n = CultureInfo.InvariantCulture;
            if (r.IsNull("GeomWKT")) return "[[" + Convert.ToDouble(r["LatA"]).ToString(n) + "," + Convert.ToDouble(r["LonA"]).ToString(n) + "],[" + Convert.ToDouble(r["LatB"]).ToString(n) + "," + Convert.ToDouble(r["LonB"]).ToString(n) + "]]";
            return "[" + string.Join(",", Regex.Matches(Convert.ToString(r["GeomWKT"]), @"(-?\d+(?:\.\d+)?)\s+(-?\d+(?:\.\d+)?)").Cast<Match>().Select(m => "[" + m.Groups[2].Value + "," + m.Groups[1].Value + "]")) + "]";
        }

        private static string Html(DataTable veze)
        {
            var v = new StringBuilder();
            foreach (DataRow r in veze.Rows)
                v.Append("[").Append(Convert.ToInt32(r["ID"])).Append(",'").Append(JsTekst(r["NazivA"])).Append(" – ").Append(JsTekst(r["NazivB"])).Append("',").Append(Tacke(r)).Append("],");
            // WebBrowser radi kao IE11, zato je ovde ES5.
            return "<!doctype html><html><head><meta charset='utf-8'><meta http-equiv='X-UA-Compatible' content='IE=edge'>" +
                "<link rel='stylesheet' href='https://unpkg.com/leaflet@1.7.1/dist/leaflet.css'><script src='https://unpkg.com/leaflet@1.7.1/dist/leaflet.js'></script>" +
                "<style>html,body,#m{height:100%;margin:0}.leaflet-div-icon.ikona{background:none;border:none}.opis{white-space:normal;width:300px;font:12px sans-serif}" +
                ".br{white-space:nowrap}.br span{display:inline-block;color:#fff;font:bold 11px sans-serif;border:1px solid #fff;border-radius:8px;padding:0 5px;box-shadow:0 0 2px #333}" +
                ".tr{display:inline-block;background:#fff;color:#333;font:bold 11px sans-serif;border:1px solid #7C8DB5;border-radius:3px;padding:1px 5px;white-space:nowrap;cursor:pointer}" +
                ".ah{border-color:" + BojaBezTrase + ";color:" + BojaBezTrase + "}.lk{display:inline-block;background:#fff;font:bold 12px sans-serif;border:2px solid #333;border-radius:3px;padding:1px 5px;white-space:nowrap}" +
                ".au{display:inline-block;background:#00796B;color:#fff;font:bold 11px sans-serif;border:1px solid #fff;border-radius:9px;padding:1px 6px;white-space:nowrap;box-shadow:0 0 2px #333}" +
                "</style></head><body><div id='m'></div><script>" +
                "var m=L.map('m',{preferCanvas:true,zoomSnap:0.5}).setView([44.2,20.9],7);" +
                "L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png',{attribution:'&copy; OpenStreetMap contributors',opacity:0.55}).addTo(m);" +
                "var v=[" + v + "],l={},i;for(i=0;i<v.length;i++){l[v[i][0]]=v[i][2];L.polyline(v[i][2],{color:'#A79E9B',weight:1.5}).bindTooltip(v[i][1],{sticky:true}).addTo(m);}" +
                "var zat=L.layerGroup().addTo(m),put=L.layerGroup().addTo(m),izb=L.layerGroup().addTo(m),nat=L.layerGroup(),zna=L.layerGroup(),lok=L.layerGroup().addTo(m),dru=L.layerGroup().addTo(m),uvek=0,delovi={};" +
                "function klik(k){return function(){window.external.Klik(k);};}" +
                "function velicina(){m.invalidateSize();return 1;}" +
                "function sloj(s,t){if(t&&!m.hasLayer(s))s.addTo(m);if(!t&&m.hasLayer(s))m.removeLayer(s);}function vidiNatpise(){sloj(nat,uvek||m.getZoom()>=9);sloj(zna,uvek||m.getZoom()>=8.5);}m.on('zoomend',vidiNatpise);" +
                "function sredina(p){return p[Math.floor(p.length/2)];}" +
                "function granice(vv,g){for(var j=0;j<vv.length;j++){var p=l[vv[j]];if(!p)continue;var b=L.latLngBounds(p);g=g?g.extend(b):b;}return g;}" +
                // Kad su na mapi sve lokomotive, brojevi i trase se vide tek na većem zumu; izabrana lokomotiva ili posao ih pokazuje uvek.
                // Više putovanja istom prugom: crtaju se od najdeblje ka najtanjoj, pa se vide sve boje.
                "function crtaj(js,js2,js3,js4,u,zum,js5,js6){dru.clearLayers();zat.clearLayers();put.clearLayers();izb.clearLayers();nat.clearLayers();zna.clearLayers();lok.clearLayers();uvek=u;delovi={};" +
                "var a=JSON.parse(js),n={},red=[],g=null,j,k,d,isti={};" +
                "for(j=0;j<a.length;j++){d=a[j];delovi[d.i]=d;for(k=0;k<d.v.length;k++){if(!l[d.v[k]])continue;n[d.v[k]]=(n[d.v[k]]||0)+1;red.push([d,d.v[k],n[d.v[k]]]);}g=granice(d.v,g);}" +
                "for(j=0;j<red.length;j++)red[j][3]=Math.min(16,3+2.5*(n[red[j][1]]-red[j][2]));red.sort(function(x,y){return y[3]-x[3];});" +
                "for(j=0;j<red.length;j++){d=red[j][0];L.polyline(l[red[j][1]],{color:d.b,weight:red[j][3],opacity:1,lineCap:'butt',dashArray:d.r?'9,7':null}).bindTooltip(d.t,{sticky:true,className:'opis'}).on('click',klik(d.i)).addTo(put);}" +
                "for(j=0;j<a.length;j++){d=a[j];if(!d.v.length||isti[d.n+d.v[0]])continue;isti[d.n+d.v[0]]=1;var s=l[d.v[Math.floor(d.v.length/2)]];if(!s)continue;" +
                "L.marker(sredina(s),{icon:L.divIcon({className:'ikona',html:'<span class=\"tr'+(d.x?' ah':'')+'\">'+d.n+'</span>',iconSize:null,iconAnchor:[-8,10]}),zIndexOffset:300}).bindTooltip(d.t,{className:'opis'}).on('click',klik(d.i)).addTo(nat);}" +
                "a=JSON.parse(js2);for(j=0;j<a.length;j++){d=a[j];var h='';for(k=0;k<d.k.length;k++)h+='<span style=\"background:'+d.k[k].b+'\">'+d.k[k].n+'</span>';" +
                "L.marker([d.a,d.o],{icon:L.divIcon({className:'ikona',html:'<div class=\"br\">'+h+'</div>',iconSize:null,iconAnchor:[8,-6]}),zIndexOffset:400}).bindTooltip(d.t,{className:'opis',direction:'top'}).addTo(zna);}" +
                "a=JSON.parse(js3);for(j=0;j<a.length;j++){d=a[j];L.marker([d.a,d.o],{icon:L.divIcon({className:'ikona',html:'<span class=\"lk\" style=\"border-color:'+d.b+';color:'+d.b+'\">'+d.n+'</span>',iconSize:null,iconAnchor:[0,26]}),zIndexOffset:600}).bindTooltip(d.t,{className:'opis'}).addTo(lok);}" +
                // Zatvori se crtaju ispod putovanja, šire od njih, a znak na sredini deonice ostaje vidljiv.
                "a=JSON.parse(js4);for(j=0;j<a.length;j++){d=a[j];if(!l[d.v])continue;var bz=d.c?'" + BojaZatvora + "':'" + BojaKoloseka + "';L.polyline(l[d.v],{color:bz,weight:13,opacity:0.45,lineCap:'butt'}).bindTooltip(d.t,{sticky:true,className:'opis'}).addTo(zat);" +
                "L.circleMarker(sredina(l[d.v]),{radius:6,color:bz,weight:3,fillColor:'#FFFFFF',fillOpacity:1}).bindTooltip(d.t,{className:'opis'}).addTo(zat);}" +
                // Drumska vožnja je prava tačkasta linija, da se ne meša sa prugom i reži vožnjom.
                "a=JSON.parse(js6);for(j=0;j<a.length;j++){d=a[j];L.polyline(d.p,{color:d.b,weight:2.5,opacity:0.9,dashArray:'2,7'}).bindTooltip(d.t,{sticky:true,className:'opis'}).addTo(dru);}" +
                "a=JSON.parse(js5);for(j=0;j<a.length;j++){d=a[j];L.marker([d.a,d.o],{icon:L.divIcon({className:'ikona',html:'<span class=\"au\">'+d.n+'</span>',iconSize:null,iconAnchor:[0,-12]}),zIndexOffset:200}).bindTooltip(d.t,{className:'opis'}).addTo(dru);}" +
                "vidiNatpise();if(zum&&g)m.fitBounds(g.pad(0.12),{maxZoom:11});return 1;}" +
                // Izabrano putovanje: svetla ivica ispod i puna debljina iznad ostalih.
                "function istakni(ids,zum){izb.clearLayers();var t=(''+ids).split(','),g=null;for(var j=0;j<t.length;j++){var d=delovi[t[j]];if(!d)continue;g=granice(d.v,g);for(var k=0;k<d.v.length;k++){var p=l[d.v[k]];if(!p)continue;" +
                "L.polyline(p,{color:'#FFFFFF',weight:15,opacity:0.9}).addTo(izb);}}" +
                "for(j=0;j<t.length;j++){d=delovi[t[j]];if(!d)continue;for(k=0;k<d.v.length;k++){p=l[d.v[k]];if(p)L.polyline(p,{color:d.b,weight:9,lineCap:'butt',dashArray:d.r?'12,8':null}).bindTooltip(d.t,{sticky:true,className:'opis'}).on('click',klik(d.i)).addTo(izb);}}" +
                "if(zum&&g)m.fitBounds(g.pad(0.2),{maxZoom:11});return 1;}" +
                "</script></body></html>";
        }
    }
}
