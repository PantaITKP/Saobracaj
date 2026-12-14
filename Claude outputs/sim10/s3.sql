select a.ID, a.Zaposleni, convert(varchar(19), a.VremeOd, 120) VremeOd, a.Ukupno Sati, a.Dnevnica TipRada, a.PravoDnevnice,
 a.Izracun, a.Razlika, a.Zarada, z.Fiksna,
 sum(case when v.ID<>43 then x.iznos else 0 end) B,
 sum(case when v.ID=33 then x.iznos else 0 end) M33,
 sum(case when v.ID=35 then x.iznos else 0 end) M35,
 sum(case when v.ID=36 then x.iznos else 0 end) M36,
 sum(case when v.ID=42 then x.iznos else 0 end) M42,
 sum(case when v.ID=34 then x.iznos else 0 end) M34,
 sum(case when v.ID=39 then x.iznos else 0 end) M39,
 sum(case when v.ID=43 then x.iznos else 0 end) R43,
 sum(case when v.ID=43 then 1 else 0 end) N43
from Aktivnosti a
join AktivnostiStavke s on s.IDNadredjena=a.ID
join VrstaAktivnosti v on v.ID=s.VrstaAktivnostiID
left join Zarada z on z.Zaposleni = a.Zaposleni
cross apply (select case when v.ObracunPoSatu=1 then v.Cena*(s.Koeficijent/100)*s.Sati else v.FisnaCena + s.BrojVagona*v.Cena*(s.Koeficijent/100) end iznos) x
where a.VremeOd >= '2026-05-01' and a.VremeOd < '2026-12-01'
group by a.ID, a.Zaposleni, a.VremeOd, a.Ukupno, a.Dnevnica, a.PravoDnevnice, a.Izracun, a.Razlika, a.Zarada, z.Fiksna
