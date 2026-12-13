select TABLE_NAME, COLUMN_NAME, DATA_TYPE from INFORMATION_SCHEMA.COLUMNS where TABLE_NAME in ('Aktivnosti','AktivnostiStavke','VrstaAktivnosti') order by TABLE_NAME, ORDINAL_POSITION;
select ID, Naziv, Cena, FisnaCena, ObracunPoSatu, Dnevnica from VrstaAktivnosti order by ID;
