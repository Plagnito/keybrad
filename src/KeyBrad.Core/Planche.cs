using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json.Serialization;

namespace KeyBrad.Core;

/// <summary>Un son de la soundboard.</summary>
public sealed class SonPlanche : Observable
{
    private string _nom = "", _fichier = "", _touche = "", _legende = "", _categorie = "";
    private int _volume = 80;
    private ModeSon _mode;
    private bool _favori;

    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Nom { get => _nom; set => Poser(ref _nom, Presets.Couper(value ?? "", 40)); }
    /// <summary>Copie gardée dans le dossier de KeyBrad : l'original peut disparaître.</summary>
    public string Fichier { get => _fichier; set => Poser(ref _fichier, value ?? ""); }
    /// <summary>
    /// Avant la 0.29, une touche à part des profils, qui ne répondait que soundboard ouverte. Ne reste que si le profil
    /// avait déjà une action sur cette touche ; voir <see cref="SonsDesProfils.Reprendre"/>.
    /// </summary>
    public string Touche { get => _touche; set => Poser(ref _touche, value ?? ""); }
    public int Volume { get => _volume; set => Poser(ref _volume, Math.Clamp(value, 0, 100)); }
    /// <summary>Ce que fait un second appui pendant que le son joue.</summary>
    public ModeSon Mode { get => _mode; set => Poser(ref _mode, Enum.IsDefined(value) ? value : ModeSon.Recommencer); }
    public bool Favori { get => _favori; set => Poser(ref _favori, value); }
    /// <summary>Rangement choisi par l'utilisateur ; vide = aucun.</summary>
    public string Categorie { get => _categorie; set => Poser(ref _categorie, Presets.Couper(value ?? "", 30).Trim()); }

    /// <summary>Les touches qui le jouent, pour l'affichage ; vide = aucune.</summary>
    [JsonIgnore] public string Legende { get => _legende; set { if (Poser(ref _legende, value ?? "")) Signaler(nameof(SansTouche)); } }
    [JsonIgnore] public bool SansTouche => Legende == "";
}

public enum GenreFiltre { Tous, Favoris, Categorie }

/// <summary>Les sons à montrer : tous, les favoris, ou une catégorie.</summary>
public sealed record FiltreSons(GenreFiltre Genre, string Nom)
{
    public static FiltreSons Tous { get; } = new(GenreFiltre.Tous, Tr("Tous"));
    public static FiltreSons Favoris { get; } = new(GenreFiltre.Favoris, Tr("Favoris"));
    public bool EstCategorie => Genre == GenreFiltre.Categorie;
    public bool EstFavoris => Genre == GenreFiltre.Favoris;
    public bool Garde(SonPlanche s) => Genre switch
    {
        GenreFiltre.Favoris => s.Favori,
        GenreFiltre.Categorie => ReglagePlanche.MemeNom(s.Categorie, Nom),
        _ => true,
    };
}

/// <summary>La soundboard : ses sons, et où vont votre voix et les sons.</summary>
public sealed class ReglagePlanche
{
    public ObservableCollection<SonPlanche> Sons { get; set; } = [];
    /// <summary>Nom du micro ; vide = celui de Windows.</summary>
    public string Micro { get; set; } = "";
    /// <summary>Nom de la sortie qui sert de micro aux autres ; vide = VB-CABLE, trouvé seul.</summary>
    public string Cable { get; set; } = "";
    public bool MicroCoupe { get; set; }
    public int VolumeMicro { get; set; } = 100;
    /// <summary>Volume des sons dans le micro : les autres les entendent souvent plus fort que votre voix.</summary>
    public int VolumeSons { get; set; } = 70;
    /// <summary>Entendre aussi les sons dans son casque.</summary>
    public bool Ecouter { get; set; } = true;
    /// <summary>La fenêtre montrait la soundboard en dernier.</summary>
    public bool Ouverte { get; set; }

    public ReglagePlanche Reparer()
    {
        Sons ??= [];
        foreach (var s in Sons.Where(s => s is null || s.Fichier == "").ToList()) Sons.Remove(s);
        Micro ??= "";
        Cable ??= "";
        (VolumeMicro, VolumeSons) = (Math.Clamp(VolumeMicro, 0, 100), Math.Clamp(VolumeSons, 0, 100));
        // Une touche, un son.
        var prises = new HashSet<string>();
        foreach (var s in Sons) if (s.Touche != "" && !prises.Add(s.Touche)) s.Touche = "";
        foreach (var s in Sons.GroupBy(s => s.Id).SelectMany(g => g.Skip(1))) s.Id = Guid.NewGuid().ToString("N")[..8];
        return this;
    }

    /// <summary>Le son qu'une touche d'un profil désigne par son nom.</summary>
    public SonPlanche? Trouver(string? nom) => Sons.FirstOrDefault(s => MemeNom(s.Nom, nom));

    /// <summary>Les noms à proposer, dans l'ordre de la soundboard.</summary>
    public List<string> Noms() => [.. Sons.Select(s => s.Nom).Where(n => n.Trim() != "").Distinct(StringComparer.CurrentCultureIgnoreCase)];

    /// <summary>
    /// Les sons dont le nom ou la catégorie contient tous ces mots, accents et majuscules ignorés. Ceux qui commencent
    /// ainsi d'abord, puis les favoris.
    /// </summary>
    public List<SonPlanche> Chercher(string texte)
    {
        var c = CultureInfo.CurrentCulture.CompareInfo;
        var mots = Mots(texte);
        // Une touche désigne un son par son nom : un doublon ou un son sans nom ne pourrait pas être choisi.
        var tous = Sons.Where(s => s.Nom.Trim() != "").DistinctBy(s => s.Nom.Trim(), StringComparer.CurrentCultureIgnoreCase);
        return [.. tous.Where(s => Contient(s, mots)).OrderBy(s => mots.Length > 0 && !c.IsPrefix(s.Nom.Trim(), mots[0], souple)).ThenBy(s => !s.Favori)];
    }

    private const CompareOptions souple = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
    private static string[] Mots(string texte) => texte.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
    private static bool Contient(SonPlanche s, string[] mots) => mots.All(m => CultureInfo.CurrentCulture.CompareInfo.IndexOf(s.Nom + " " + s.Categorie, m, souple) >= 0);

    // ---------- Rangement ----------

    /// <summary>Les catégories employées, par ordre alphabétique : une catégorie vide n'existe plus.</summary>
    public List<string> Categories() => [.. Sons.Select(s => s.Categorie).Where(c => c != "").Distinct(StringComparer.CurrentCultureIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase)];

    /// <summary>Les sons à montrer, dans l'ordre de la soundboard.</summary>
    public List<SonPlanche> Montrer(FiltreSons filtre, string texte)
    {
        var mots = Mots(texte);
        return [.. Sons.Where(s => filtre.Garde(s) && Contient(s, mots))];
    }

    /// <summary>Range un son. « rires » rejoint « Rires » plutôt que d'ouvrir une seconde catégorie.</summary>
    public void Ranger(SonPlanche s, string categorie) => s.Categorie = Categories().Find(c => MemeNom(c, categorie)) ?? categorie;

    /// <summary>Renomme une catégorie ; vide = ses sons n'en ont plus. Les sons restent.</summary>
    public void RenommerCategorie(string ancienne, string nouvelle)
    {
        var siens = Sons.Where(s => MemeNom(s.Categorie, ancienne)).ToList();
        foreach (var s in siens) s.Categorie = "";
        if (nouvelle.Trim() != "") foreach (var s in siens) Ranger(s, nouvelle);
    }

    /// <summary>Donne à ce son un nom que nul autre ne porte : « Rire », puis « Rire (2) ».</summary>
    public void NommerSeul(SonPlanche s)
    {
        var nom = s.Nom.Trim() is { Length: > 0 } n ? n : Tr("Son");
        s.Nom = nom;
        for (var i = 2; Sons.Any(x => x != s && MemeNom(x.Nom, s.Nom)); i++)
        {
            var fin = $" ({i})";
            s.Nom = Presets.Couper(nom, 40 - fin.Length).TrimEnd() + fin;
        }
    }

    public static bool MemeNom(string? a, string? b) => string.Equals((a ?? "").Trim(), (b ?? "").Trim(), StringComparison.CurrentCultureIgnoreCase);

    /// <summary>Gain à partir d'un volume de 0 à 100 : une courbe au carré suit mieux l'oreille.</summary>
    public static float Gain(int volume) => (float)Math.Pow(Math.Clamp(volume, 0, 100) / 100.0, 2);
}

/// <summary>Les touches des profils qui jouent un son de la soundboard, par son nom.</summary>
public static class SonsDesProfils
{
    public const string Extension = "soundboard", Commande = "jouer";

    public static bool Joue(Etape e) => e is EtapeExtension { Extension: Extension, Commande: Commande };
    public static bool Joue(Etape e, string nom) => Joue(e) && ReglagePlanche.MemeNom(((EtapeExtension)e).Valeur, nom);

    /// <summary>Ce qu'on pose sur une touche pour qu'elle joue ce son.</summary>
    public static Affectation Pour(SonPlanche s) => new() { Nom = s.Nom, Etapes = { new EtapeExtension { Extension = Extension, Commande = Commande, Valeur = s.Nom } } };

    /// <summary>
    /// Les touches données aux sons avant la 0.29 passent dans le profil en service : elles répondent alors soundboard
    /// ouverte ou non. Une touche qui a déjà une action dans ce profil la garde. Rend le nombre de touches reprises.
    /// </summary>
    public static int Reprendre(Reglages r)
    {
        if (r.Extensions.GetValueOrDefault(Extension) is not { Active: true }) return 0;
        var f = r.Fiche;
        var p = f.Profils.First(x => x.Id == f.ProfilActif);
        var plan = (f.PlanNomme(f.Plan) ?? PlanClavier.Complet).Avec(f.Ajoutees, f.Codes);
        var n = 0;
        foreach (var s in r.Planche.Sons.Where(s => s.Touche != "").ToList())
        {
            if (plan.Touche(s.Touche) is null || p.Touches.GetValueOrDefault(s.Touche) is { EstVide: false }) continue;
            if (r.Planche.Trouver(s.Nom) != s || s.Nom.Trim() == "") r.Planche.NommerSeul(s);
            p.Touches[s.Touche] = Pour(s);
            s.Touche = "";
            n++;
        }
        return n;
    }

    /// <summary>Retire ce son des touches de ces profils ; une touche qui ne faisait que ça redevient libre. Rend le nombre de touches changées.</summary>
    public static int Retirer(IEnumerable<Profil> profils, string nom)
    {
        var n = 0;
        foreach (var p in profils)
            foreach (var (id, a) in p.Touches.ToList())
            {
                if (a.Retirer(e => Joue(e, nom)) == 0) continue;
                if (!a.Toutes.Any()) p.Touches.Remove(id);
                n++;
            }
        return n;
    }

    /// <summary>
    /// Un son renommé garde ses touches : elles prennent le nouveau nom, et leur étiquette aussi quand c'était celle du son.
    /// Rien ne change si un autre son porte encore l'ancien nom. Rend le nombre de touches suivies.
    /// </summary>
    public static int Renommer(Reglages r, string ancien, string nouveau)
    {
        if (ancien.Trim() == nouveau.Trim() || r.Planche.Trouver(ancien) is not null) return 0;
        var n = 0;
        foreach (var a in r.Claviers.Values.SelectMany(f => f.Profils).SelectMany(p => p.Touches.Values))
        {
            var suivie = false;
            foreach (var e in a.Toutes.OfType<EtapeExtension>().Where(e => Joue(e) && ReglagePlanche.MemeNom(e.Valeur, ancien)))
            {
                e.Valeur = nouveau;
                suivie = true;
            }
            if (!suivie) continue;
            if (ReglagePlanche.MemeNom(a.Nom, ancien)) a.Nom = nouveau;
            n++;
        }
        return n;
    }
}

/// <summary>Mélange la voix et les sons, en 48 kHz stéréo 16 bits. Ne connaît pas Windows : essayé tel quel.</summary>
public sealed class Melangeur
{
    public const int Frequence = 48000, Canaux = 2;

    private sealed class Voix(string cle, short[] echantillons, float gain)
    {
        public readonly string Cle = cle;
        public readonly short[] E = echantillons;
        public readonly float Gain = gain;
        public int Pos;
    }

    private readonly List<Voix> _voix = [];
    private readonly object _verrou = new();

    public volatile float GainMicro = 1;
    public volatile bool MicroCoupe;

    public int EnCours { get { lock (_verrou) return _voix.Count; } }
    /// <summary>Arrête ce son. Vrai s'il jouait.</summary>
    public bool Arreter(string cle) { lock (_verrou) return _voix.RemoveAll(v => v.Cle == cle) > 0; }

    /// <param name="stereo">Déjà en 48 kHz stéréo : voir <see cref="VersTable"/>.</param>
    public void Jouer(string cle, short[] stereo, float gain, ModeSon mode)
    {
        lock (_verrou)
        {
            if (mode != ModeSon.Superposer && _voix.RemoveAll(v => v.Cle == cle) > 0 && mode == ModeSon.MarcheArret) return;
            _voix.Add(new(cle, stereo, gain));
        }
    }

    public void ToutArreter() { lock (_verrou) _voix.Clear(); }

    /// <summary>Remplit la sortie. Le micro peut être plus court : le reste est du silence.</summary>
    public void Remplir(Span<short> sortie, ReadOnlySpan<short> micro)
    {
        Span<float> somme = sortie.Length <= 4096 ? stackalloc float[sortie.Length] : new float[sortie.Length];
        somme.Clear();
        if (!MicroCoupe)
        {
            var g = GainMicro;
            for (var i = 0; i < Math.Min(micro.Length, somme.Length); i++) somme[i] = micro[i] * g;
        }
        lock (_verrou)
        {
            foreach (var v in _voix)
            {
                var n = Math.Min(v.E.Length - v.Pos, somme.Length);
                for (var i = 0; i < n; i++) somme[i] += v.E[v.Pos + i] * v.Gain;
                v.Pos += n;
            }
            _voix.RemoveAll(v => v.Pos >= v.E.Length);
        }
        for (var i = 0; i < sortie.Length; i++) sortie[i] = (short)Math.Clamp(somme[i], short.MinValue, short.MaxValue);
    }

    /// <summary>Remet un son décodé en 48 kHz stéréo, par interpolation linéaire.</summary>
    public static short[] VersTable(SonDecode s)
    {
        var c = Math.Max(1, s.Canaux);
        var images = s.Echantillons.Length / c;
        if (c == Canaux && s.Frequence == Frequence) return s.Echantillons;
        if (images == 0 || s.Frequence <= 0) return [];
        var total = (int)Math.Min((long)images * Frequence / s.Frequence, int.MaxValue / 2);
        var o = new short[total * 2];
        var pas = (double)s.Frequence / Frequence;
        for (var i = 0; i < total; i++)
        {
            var src = i * pas;
            var a = Math.Min((int)src, images - 1);
            var b = Math.Min(a + 1, images - 1);
            var t = (float)(src - a);
            short Canal(int image, int k) => s.Echantillons[image * c + Math.Min(k, c - 1)];
            o[2 * i] = (short)(Canal(a, 0) + (Canal(b, 0) - Canal(a, 0)) * t);
            o[2 * i + 1] = (short)(Canal(a, 1) + (Canal(b, 1) - Canal(a, 1)) * t);
        }
        return o;
    }
}

/// <summary>File de la voix entre le micro et la sortie, qui n'ont pas la même horloge : garde le retard court.</summary>
public sealed class Anneau(int capacite)
{
    private readonly short[] _b = new short[capacite];
    private readonly object _verrou = new();
    private int _debut, _n;

    public int Disponibles { get { lock (_verrou) return _n; } }

    public void Ecrire(ReadOnlySpan<short> d)
    {
        lock (_verrou)
            foreach (var x in d)
            {
                if (_n == _b.Length) { _debut = (_debut + 1) % _b.Length; _n--; }
                _b[(_debut + _n) % _b.Length] = x;
                _n++;
            }
    }

    private bool _amorcee;

    /// <summary>
    /// Rend un bloc entier, ou rien. Le micro et le câble n'ont pas la même horloge : sans <paramref name="reserve"/>, chaque bloc
    /// en retard deviendrait un trou, et des dizaines de trous par seconde font une voix de robot. Au-delà de
    /// <paramref name="retardMax"/> en attente, le plus ancien est sauté d'un coup, pour que la voix ne prenne pas de retard.
    /// </summary>
    public int Lire(Span<short> d, int reserve, int retardMax)
    {
        lock (_verrou)
        {
            if (!_amorcee && _n < reserve + d.Length) return 0;
            _amorcee = true;
            // Vide : on se remet à constituer la réserve. Un seul trou, au lieu d'un par bloc.
            if (_n < d.Length) { _amorcee = false; return 0; }
            // Garder un nombre pair : la gauche et la droite ne doivent pas s'inverser.
            if (_n > retardMax) { var saut = (_n - reserve - d.Length) & ~1; _debut = (_debut + saut) % _b.Length; _n -= saut; }
            var n = d.Length & ~1;
            for (var i = 0; i < n; i++) d[i] = _b[(_debut + i) % _b.Length];
            _debut = (_debut + n) % _b.Length;
            _n -= n;
            return n;
        }
    }
}

/// <summary>
/// Envoie votre voix et les sons dans une sortie audio qui sert de micro aux autres, comme VB-CABLE.
/// Rien n'est enregistré : la voix passe du micro au câble au fil de l'eau, par WASAPI.
/// </summary>
public sealed class TableMicro : IDisposable
{
    /// <summary>Réserve de voix gardée avant de la rendre (30 ms), et retard au-delà duquel on rattrape (120 ms), en échantillons.</summary>
    private const int Reserve = Melangeur.Frequence * Melangeur.Canaux * 30 / 1000, RetardMax = Melangeur.Frequence * Melangeur.Canaux * 120 / 1000;

    public static List<string> Micros() => Wasapi.Noms(Wasapi.Sens.Entree);
    public static List<string> Sorties() => Wasapi.Noms(Wasapi.Sens.Sortie);

    /// <summary>L'entrée de VB-CABLE, que Windows nomme « CABLE Input ».</summary>
    public static string? TrouverCable(IEnumerable<string> sorties)
    {
        var l = sorties.ToList();
        return l.FirstOrDefault(s => s.StartsWith("CABLE Input", StringComparison.OrdinalIgnoreCase))
            ?? l.FirstOrDefault(s => s.Contains("VB-Audio", StringComparison.OrdinalIgnoreCase) && s.Contains("Input", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Un nom gardé par une version d'avant, coupé à 31 caractères, retrouve son appareil.</summary>
    public static string? Retrouver(IEnumerable<string> noms, string garde) => noms.FirstOrDefault(n => Wasapi.Meme(n, garde));

    public Melangeur Melangeur { get; } = new();
    private readonly Anneau _voix = new(Melangeur.Frequence * Melangeur.Canaux);
    private readonly FluxWasapi _cable;
    private readonly FluxWasapi? _micro;
    private short[] _tampon = [];

    /// <summary>Remplissages du câble depuis l'ouverture : la preuve que Windows les reprend.</summary>
    internal long Blocs;
    /// <summary>Échantillons reçus du micro, et paquets que Windows a dit incomplets.</summary>
    internal long Recus, Pertes;
    /// <summary>Pour les essais : chaque paquet reçu du micro, dans l'ordre.</summary>
    internal Action<short[]>? Capte;
    /// <summary>Fois où le câble avait tout joué avant d'être resservi.</summary>
    internal long Vides => Interlocked.Read(ref _cable.Vides);

    /// <summary>Panne survenue en route, à dire à l'utilisateur ; null si tout va bien.</summary>
    public string? Panne => _cable.Panne ?? _micro?.Panne;

    /// <param name="micro">Nom du micro ; vide = celui de Windows ; null = pas de micro, les sons seulement.</param>
    /// <param name="cable">Nom de la sortie qui sert de micro aux autres.</param>
    public TableMicro(string? micro, string cable)
    {
        _cable = new FluxWasapi(Wasapi.Sens.Sortie, cable, Remplir, null, TimeSpan.FromMilliseconds(40));
        if (micro is null) return;
        try { _micro = new FluxWasapi(Wasapi.Sens.Entree, micro == "" ? null : micro, null, Recevoir, TimeSpan.FromMilliseconds(100)); }
        catch { _cable.Dispose(); throw; }
    }

    private void Remplir(Span<short> sortie)
    {
        if (_tampon.Length < sortie.Length) _tampon = new short[sortie.Length];
        var voix = _tampon.AsSpan(0, sortie.Length);
        var n = _voix.Lire(voix, Reserve, RetardMax);
        Melangeur.Remplir(sortie, voix[..n]);
        Interlocked.Increment(ref Blocs);
    }

    private void Recevoir(ReadOnlySpan<short> entree, bool perte)
    {
        _voix.Ecrire(entree);
        Interlocked.Add(ref Recus, entree.Length);
        if (perte) Interlocked.Increment(ref Pertes);
        Capte?.Invoke(entree.ToArray());
    }

    public void Dispose()
    {
        _micro?.Dispose();
        _cable.Dispose();
    }
}

/// <summary>
/// Les sons de KeyBrad vont dans le casque, comme avant ; quand la soundboard a un câble, aussi dans le micro des autres.
/// </summary>
public sealed class MixeurPlanche(MixeurWindows casque) : IMixeur
{
    private readonly Dictionary<string, (DateTime Date, short[] Son)> _stereo = [];
    private readonly object _verrou = new();

    public volatile TableMicro? Table;
    public volatile bool Ecouter = true;
    public volatile float GainSons = ReglagePlanche.Gain(70);

    public void Jouer(string cle, EtapeSon son)
    {
        var t = Table;
        if (son.Mode == ModeSon.MarcheArret)
        {
            // Le casque et le câble ne finissent pas au même instant : une seule décision pour les deux, sinon l'un
            // s'arrêterait pendant que l'autre repart.
            var jouait = casque.Arreter(cle);
            jouait |= t?.Melangeur.Arreter(cle) == true;
            if (jouait) return;
        }
        if (Ecouter || t is null) casque.Jouer(cle, son);
        if (t is not null) t.Melangeur.Jouer(cle, Stereo(son.Fichier), ReglagePlanche.Gain(son.Volume) * GainSons, son.Mode);
    }

    private short[] Stereo(string fichier)
    {
        var date = File.GetLastWriteTimeUtc(fichier);
        lock (_verrou)
        {
            if (_stereo.TryGetValue(fichier, out var c) && c.Date == date) return c.Son;
            if (_stereo.Values.Sum(x => (long)x.Son.Length * 2) > 300_000_000) _stereo.Clear();
        }
        var s = Melangeur.VersTable(casque.Charger(fichier));
        lock (_verrou) _stereo[fichier] = (date, s);
        return s;
    }

    public void ToutArreter()
    {
        casque.ToutArreter();
        Table?.Melangeur.ToutArreter();
    }

    public void Dispose() => ToutArreter();
}

/// <summary>Une extension qui vit dans KeyBrad même : ses commandes ne passent pas par un autre programme.</summary>
public sealed class PontAvecLocales(IPont pont, string id, Func<string, string, Task<string>> locale) : IPont
{
    public Task<string> Executer(string extension, string commande, string valeur) =>
        extension == id ? locale(commande, valeur) : pont.Executer(extension, commande, valeur);
}
