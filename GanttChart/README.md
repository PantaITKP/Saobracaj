# GanttChart (Braincase.GanttChart)

WinForms kontrola gantograma, preuzeta iz https://github.com/jakesee/ganttchart
(grana `master`, commit `71bebd43c202002a81eb6cef1867f66198261ac0`, 2.8.2025).
Licenca je MIT, © 2012 Jake See (`LICENSE.md`).

U programu je koristi `Saobracaj/Planiranje/Kontrole/RasporedLokomotiva.cs`
(gantogram lokomotiva na ekranu Taskovi). Preuzet je samo projekat biblioteke
(`GanttChart/`), bez primera, testova i dokumentacije iz repozitorijuma.

## Izmene u odnosu na izvor

1. `GanttChart.csproj`: cilja .NET Framework 4.8, kao Saobracaj (do dorade mobile 007 oba su bila na 4.6.1).
   Debug i Release važe za svaku platformu, da prođe i direktan build `Saobracaj.csproj` za x64/x86.
2. `Chart.cs`, `TimelinePaintEventArgs`: `Minor`, `Major` i `Handled` su javni i mogu da se menjaju,
   a `Chart` crta oznake koje je postavio `PaintTimeline`. U izvoru su bili privatni, pa se oznake ose
   nisu mogle promeniti (služi za nazive dana i meseci na srpskom).
3. `Chart.cs`: uglovi zbirne trake grupe i razmak natpisa od trake su najviše pola visine trake
   (u izvoru pola kolone, što je u prikazu po danima i do 75 px).
4. `Chart.cs`: veličina prikaza se računa po samoj kontroli, a ne po roditelju
   (klizači su se pojavljivali i kad sve staje).
5. `Viewport.cs`: kad se klizač sakrije, vraća se na nulu i maksimum mu je nula.
   U izvoru je prikaz ostajao pomeren van sadržaja, bez klizača za povratak.

Kod biblioteke se inače ne menja. Ponašanje za program se podešava u nasleđenoj kontroli.
