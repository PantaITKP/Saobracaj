-- ukupno po mesecu (2026) za proveru koji period odgovara CSV-u
select YEAR(VremeOd) g, MONTH(VremeOd) m, count(distinct a.ID) smena,
 sum(case when v.ObracunPoSatu=1 then v.Cena*(s.Koeficijent/100)*s.Sati else v.FisnaCena + s.BrojVagona*v.Cena*(s.Koeficijent/100) end) uk
from Aktivnosti a join AktivnostiStavke s on s.IDNadredjena=a.ID join VrstaAktivnosti v on v.ID=s.VrstaAktivnostiID
where a.VremeOd >= '2026-04-01'
group by YEAR(VremeOd), MONTH(VremeOd) order by 1,2;

-- garantovani iznosi koje je program upisao (Zarada kad postoji Razlika)
select a.PravoDnevnice, case when a.Ukupno<=7 then 'pola' else 'cela' end smena, a.Zarada, count(*) n
from Aktivnosti a where a.VremeOd >= '2026-01-01' and a.Razlika > 0
group by a.PravoDnevnice, case when a.Ukupno<=7 then 'pola' else 'cela' end, a.Zarada order by 1,2,4 desc;
