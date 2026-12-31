using KeyBrad.Core;

// Petit programme séparé : lui seul demande les droits administrateur, jamais KeyBrad.
// etat | simuler <interface> <clavier pour écrire> | reserver <interface> <clavier pour écrire> | rendre [<interface>]   [--pause]

Console.OutputEncoding = System.Text.Encoding.UTF8;
var pause = args.Contains("--pause");
const string OptionLangue = "--langue=";
var a = args.Where(x => x != "--pause" && !x.StartsWith(OptionLangue)).ToArray();
Langue.Choisir(args.FirstOrDefault(x => x.StartsWith(OptionLangue))?[OptionLangue.Length..] ?? Langue.Enregistree(Stockage.DossierParDefaut));
var journal = new List<string>();

void Dire(string s) { Console.WriteLine(s); journal.Add($"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {s}"); }

var code = ResultatPilote.Refuse;
try
{
    switch (a.FirstOrDefault())
    {
        case "etat":
            var l = PiloteClavier.Lister();
            if (l.Count == 0) Dire(Tr("Aucun clavier n'est réservé à PlagniDeck."));
            foreach (var e in l) Dire($"{e.Id}  {(e.Present ? Tr("branché") : "absent")}  {(e.Reservee ? Tr("réservé à PlagniDeck") : Tr("à rendre"))} ({e.Service})");
            foreach (var e in PiloteClavier.Candidats().Where(e => e.Normale)) Dire(TrF($"{e.Id}  clavier normal, utilisable : {PiloteClavier.NomUsb(e.Id)}"));
            foreach (var e in l.Where(e => e.Present))
                if (PiloteClavier.AnnexesActives(e.Id) is { Count: > 0 } actives) Dire(TrF($"{e.Id}  {actives.Count} clavier(s) annexe(s) encore actifs : au-delà de six touches tenues, Windows les reçoit"));
            foreach (var e in PiloteClavier.AnnexesCoupees()) Dire(TrF($"{e.Id}  {(e.Present ? Tr("branché") : "absent")}  clavier annexe {(e.Active ? Tr("à rendre") : Tr("coupé"))}"));
            code = ResultatPilote.Fait;
            break;
        case "simuler" when a.Length == 3: code = PiloteClavier.Reserver(a[1], a[2], Dire, simuler: true); break;
        case "reserver" when a.Length == 3: code = PiloteClavier.Reserver(a[1], a[2], Dire); break;
        case "rendre" when a.Length == 1: code = PiloteClavier.RendreTout(Dire); break;
        case "rendre" when a.Length == 2: code = PiloteClavier.RendreTout(Dire, a[1]); break;
        default: Dire(Tr("Usage : etat | simuler <interface> <clavier pour écrire> | reserver <interface> <clavier pour écrire> | rendre [<interface>]   [--pause]")); break;
    }
}
catch (Exception e) { Dire(Tr("Échec : ") + e.Message); code = ResultatPilote.Echec; }

if (a.FirstOrDefault() is "reserver" or "rendre")
    try
    {
        Directory.CreateDirectory(Stockage.DossierParDefaut);
        File.AppendAllLines(Path.Combine(Stockage.DossierParDefaut, "pilote.log"), journal);
    }
    catch (IOException) { }

if (pause) { Console.WriteLine(Tr("\nAppuyez sur une touche pour fermer.")); Console.ReadKey(true); }
return (int)code;
