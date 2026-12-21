using System.IO;
using KeyBrad.Core;

namespace KeyBrad.App;

/// <summary>La soundboard : quand elle est ouverte, chaque touche réglée joue son son, et le câble le porte aux autres.</summary>
public sealed partial class Atelier
{
    public const string IdPlanche = "soundboard";

    private readonly MixeurPlanche _sonsPlanche;
    private TableMicro? _table;
    private SonPlanche? _attente;

    public ReglagePlanche Planche => Reglages.Planche;
    public string DossierSons => Path.Combine(Dossier, "sons");
    public bool PlancheActive => ExtensionsActives.Contains(IdPlanche);

    /// <summary>La fenêtre montre la soundboard au lieu du clavier, et les touches jouent ses sons.</summary>
    public bool ModePlanche
    {
        get => PlancheActive && Planche.Ouverte;
        set
        {
            if (value == ModePlanche || value && !PlancheActive) return;
            Planche.Ouverte = value;
            if (value) Selection = null;
            ToucheAttendue = null;
            LegendesPlanche();
            Signaler();
            Planifier();
        }
    }

    // ---------- Micro et câble ----------

    public IReadOnlyList<string> Micros { get; private set; } = [];
    public IReadOnlyList<string> Cables { get; private set; } = [];
    /// <summary>Phrase qui dit où partent la voix et les sons.</summary>
    public string EtatMicro { get; private set; } = "";
    public bool CableAbsent { get; private set; }
    public bool MicroEnService => _table is not null;

    public string MicroChoisi
    {
        get => Planche.Micro == "" ? MicroWindows : Planche.Micro;
        // Null : la liste vient d'être remplacée, ce n'est pas un choix de l'utilisateur.
        set { if (value is null || value == MicroChoisi) return; Planche.Micro = value == MicroWindows ? "" : value; AccorderPlanche(); Planifier(); }
    }

    public string CableChoisi
    {
        get => Planche.Cable == "" ? TableMicro.TrouverCable(Cables) ?? "" : Planche.Cable;
        set { if (value is null || value == CableChoisi) return; Planche.Cable = value == TableMicro.TrouverCable(Cables) ? "" : value; AccorderPlanche(); Planifier(); }
    }

    private static string MicroWindows => Tr("Micro de Windows");

    public bool MicroCoupe
    {
        get => Planche.MicroCoupe;
        set { Planche.MicroCoupe = value; if (_table is { } t) t.Melangeur.MicroCoupe = value; DireEtatMicro(); Signaler(); Planifier(); }
    }

    public int VolumeMicro
    {
        get => Planche.VolumeMicro;
        set { Planche.VolumeMicro = Math.Clamp(value, 0, 100); if (_table is { } t) t.Melangeur.GainMicro = ReglagePlanche.Gain(Planche.VolumeMicro); Planifier(); }
    }

    public int VolumeSons
    {
        get => Planche.VolumeSons;
        set { Planche.VolumeSons = Math.Clamp(value, 0, 100); _sonsPlanche.GainSons = ReglagePlanche.Gain(Planche.VolumeSons); Planifier(); }
    }

    public bool EcouterSons
    {
        get => Planche.Ecouter;
        set { Planche.Ecouter = _sonsPlanche.Ecouter = value; Planifier(); }
    }

    /// <summary>Ouvre ou referme le passage de la voix vers le câble, selon l'extension et les appareils présents.</summary>
    public void AccorderPlanche()
    {
        FermerPlanche();
        _sonsPlanche.Ecouter = Planche.Ecouter;
        _sonsPlanche.GainSons = ReglagePlanche.Gain(Planche.VolumeSons);
        if (!PlancheActive)
        {
            (EtatMicro, CableAbsent) = ("", false);
            Signaler(null);
            return;
        }
        // Remplacer une liste égale ferait perdre son choix à la liste déroulante.
        if (new List<string> { MicroWindows }.Concat(TableMicro.Micros()).ToList() is var m && !m.SequenceEqual(Micros)) Micros = m;
        if (TableMicro.Sorties() is var c && !c.SequenceEqual(Cables)) Cables = c;
        // Avant la 0.26.1, les noms étaient coupés à 31 caractères.
        if (Planche.Micro != "" && TableMicro.Retrouver(Micros, Planche.Micro) is { } m2) Planche.Micro = m2;
        if (Planche.Cable != "" && TableMicro.Retrouver(Cables, Planche.Cable) is { } c2) Planche.Cable = c2;
        var cable = CableChoisi;
        CableAbsent = TableMicro.TrouverCable(Cables) is null && Planche.Cable == "";
        if (cable == "" || !Cables.Contains(cable))
        {
            EtatMicro = CableAbsent
                ? Tr("VB-CABLE n'est pas installé : les sons ne vont que dans votre casque. Installez-le pour que les autres les entendent.")
                : TrF($"La sortie « {Planche.Cable} » est absente : les sons ne vont que dans votre casque.");
        }
        else
        {
            try
            {
                _table = new TableMicro(Planche.Micro, cable);
                _table.Melangeur.MicroCoupe = Planche.MicroCoupe;
                _table.Melangeur.GainMicro = ReglagePlanche.Gain(Planche.VolumeMicro);
                _sonsPlanche.Table = _table;
                DireEtatMicro();
            }
            catch (InvalidOperationException e) { EtatMicro = Tr("Le micro des autres ne marche pas : ") + e.Message + "."; }
        }
        LegendesPlanche();
        Signaler(null);
    }

    private void DireEtatMicro()
    {
        if (_table is null) return;
        EtatMicro = (Planche.MicroCoupe ? Tr("Votre voix est coupée ; les sons partent") : Tr("Votre voix et les sons partent"))
            + TrF($" dans « {CableChoisi} ». Dans Discord ou votre jeu, choisissez le micro « CABLE Output ».");
        Signaler(nameof(EtatMicro));
    }

    private void FermerPlanche()
    {
        _sonsPlanche.Table = null;
        _table?.Dispose();
        _table = null;
    }

    // ---------- Sons ----------

    public void LegendesPlanche()
    {
        foreach (var s in Planche.Sons) s.Legende = s.Touche == "" ? "" : Touches.FirstOrDefault(t => t.Id == s.Touche)?.Legende is { Length: > 0 } l ? l : s.Touche;
    }

    /// <summary>Copie les fichiers dans le dossier de KeyBrad. Rend le nombre de sons ajoutés.</summary>
    public int AjouterSons(IEnumerable<(string Fichier, string Nom)> sons)
    {
        Directory.CreateDirectory(DossierSons);
        var n = 0;
        string? panne = null;
        foreach (var (fichier, nom) in sons)
        {
            try
            {
                if (new FileInfo(fichier).Length > 100L << 20) { panne = TrF($"« {Path.GetFileName(fichier)} » est trop gros pour un son"); continue; }
                var s = new SonPlanche { Nom = nom.Trim() is { Length: > 0 } x ? x : Path.GetFileNameWithoutExtension(fichier) };
                var copie = Path.Combine(DossierSons, s.Id + Path.GetExtension(fichier).ToLowerInvariant());
                File.Copy(fichier, copie, true);
                s.Fichier = copie;
                Planche.Sons.Add(s);
                n++;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { panne = e.Message; }
        }
        Planifier();
        if (panne is not null) Dire("", Tr("Un son n'a pas pu être ajouté : ") + panne, true);
        else if (n > 0) Dire("", n == 1 ? Tr("Son ajouté. Clic droit dessus pour lui donner une touche.") : TrF($"{n} sons ajoutés. Clic droit sur un son pour lui donner une touche."), false);
        return n;
    }

    public void JouerSon(SonPlanche s)
    {
        try { _sonsPlanche.Jouer("planche|" + s.Id, EtapeDe(s)); }
        catch (Exception e) when (e is InvalidOperationException or IOException) { Dire(s.Nom, e.Message, true); }
    }

    public void ArreterSons() => _sonsPlanche.ToutArreter();

    public void SupprimerSon(SonPlanche s)
    {
        Planche.Sons.Remove(s);
        if (_attente == s) ToucheAttendue = null;
        // Seulement notre copie, jamais un fichier de l'utilisateur.
        if (Path.GetDirectoryName(s.Fichier) is { } d && string.Equals(Path.GetFullPath(d), Path.GetFullPath(DossierSons), StringComparison.OrdinalIgnoreCase))
            try { File.Delete(s.Fichier); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        Planifier();
    }

    public void RenommerSon(SonPlanche s, string nom)
    {
        var ancien = s.Nom;
        s.Nom = nom;
        SonsDesProfils.Renommer(Reglages, ancien, s.Nom);
        Planifier();
    }

    public void RetirerTouche(SonPlanche s) { s.Touche = ""; LegendesPlanche(); Planifier(); }

    /// <summary>Son qui attend la prochaine touche appuyée sur le second clavier.</summary>
    public SonPlanche? ToucheAttendue
    {
        get => _attente;
        set
        {
            _attente = value;
            Signaler();
            if (value is not null) Dire(value.Nom, Tr("Appuyez sur la touche du second clavier qui jouera ce son."), false);
        }
    }

    private static EtapeSon EtapeDe(SonPlanche s) => new() { Fichier = s.Fichier, Volume = s.Volume, Mode = ModeSon.Recommencer };

    /// <summary>Vrai si la touche a servi à la soundboard.</summary>
    private bool RecevoirPlanche(ToucheVue t)
    {
        if (_attente is { } choisi)
        {
            foreach (var autre in Planche.Sons.Where(x => x.Touche == t.Id && x != choisi)) autre.Touche = "";
            choisi.Touche = t.Id;
            ToucheAttendue = null;
            LegendesPlanche();
            Planifier();
            Dire(t.Legende, TrF($"jouera « {choisi.Nom} »."), false);
            return true;
        }
        if (!ModePlanche || Planche.Sons.FirstOrDefault(x => x.Touche == t.Id) is not { } s) return false;
        if (!File.Exists(s.Fichier)) { Dire(t.Legende, Tr("le fichier de ce son a disparu"), true); return true; }
        Moteur.Enfoncer(t.Id, new Affectation { Nom = s.Nom, Etapes = { EtapeDe(s) } }, t.Legende);
        return true;
    }

    /// <summary>Commandes que les touches d'un profil envoient à la soundboard.</summary>
    private Task<string> CommandePlanche(string commande, string valeur)
    {
        if (!PlancheActive) throw new ExtensionEnEchec(Tr("l'extension Soundboard n'est pas activée. Bouton « + » des profils, puis « Extensions… »"));
        return _ui.InvokeAsync(() => commande switch
        {
            "jouer" => JouerNomme(valeur),
            "mode" => (ModePlanche = !ModePlanche) ? Tr("Soundboard ouverte") : Tr("Soundboard fermée"),
            "silence" => Faire(ArreterSons, Tr("Sons arrêtés")),
            "micro" => (MicroCoupe = !MicroCoupe) ? Tr("Voix coupée") : Tr("Voix rouverte"),
            _ => throw new ExtensionEnEchec(Tr("commande inconnue")),
        }).Task;

        static string Faire(Action a, string dit) { a(); return dit; }
    }

    /// <summary>Une touche d'un profil joue un son de la soundboard, ouverte ou non.</summary>
    private string JouerNomme(string nom)
    {
        if (Planche.Trouver(nom) is not { } s)
            throw new ExtensionEnEchec(nom.Trim() == "" ? Tr("aucun son choisi") : TrF($"aucun son « {nom.Trim()} » dans la soundboard"));
        if (!File.Exists(s.Fichier)) throw new ExtensionEnEchec(Tr("le fichier de ce son a disparu"));
        try { _sonsPlanche.Jouer("planche|" + s.Id, EtapeDe(s)); }
        catch (Exception e) when (e is InvalidOperationException or IOException) { throw new ExtensionEnEchec(e.Message); }
        return s.Nom;
    }

    public string EtatPlanche() => EtatMicro;
}
