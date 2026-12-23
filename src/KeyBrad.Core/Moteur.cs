namespace KeyBrad.Core;

public interface IMixeur : IDisposable
{
    void Jouer(string cle, EtapeSon son);
    void ToutArreter();
}

/// <summary>L'image du clavier par-dessus le jeu.</summary>
public interface IAntiseche
{
    bool Visible { get; }
    void Montrer();
    void Cacher();
}

public sealed record Trace(DateTime Quand, string Touche, string Texte, bool Erreur);

/// <summary>Exécute ce qui est affecté aux touches. Ne connaît ni l'interface, ni le clavier réel.</summary>
public sealed class Moteur(TouchesTenues tenues, IMixeur mixeur, ILanceur lanceur) : IDisposable
{
    /// <summary>Durée d'un appui bref : assez longue pour qu'un jeu à 30 images/s la voie.</summary>
    public int DureeAppuiMs { get; init; } = 45;

    /// <summary>Au-delà, un appui est long.</summary>
    public int AppuiLongMs { get; init; } = 450;
    /// <summary>Temps laissé pour appuyer une seconde fois.</summary>
    public int DoubleAppuiMs { get; init; } = 280;

    /// <summary>Un appui dont on ne sait pas encore s'il est court, long ou double.</summary>
    private sealed class Attente(string libelle, Affectation a)
    {
        public readonly string Libelle = libelle;
        // Copies : changer de profil pendant l'appui ne change rien à la suite en cours.
        public readonly Etape[] Court = [.. a.Etapes], Long = [.. a.Longues], Double = [.. a.Doubles];
        public CancellationTokenSource Delai = new();
        public bool Relachee;
    }

    private sealed class Execution
    {
        public readonly CancellationTokenSource Arret = new();
        public readonly TaskCompletionSource Relachee = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task Tache = Task.CompletedTask;
    }

    private readonly object _verrou = new();
    private readonly HashSet<string> _enfoncees = [];
    private readonly Dictionary<string, Execution> _enCours = [];
    private readonly Dictionary<string, Attente> _attentes = [];

    /// <summary>Le jeu doit être devant : ailleurs, ses touches s'écriraient dans un texte. Réglable pour les essais.</summary>
    public Func<Logiciel, bool> JeuDevant { get; init; } = x => x.Devant;

    /// <summary>Vers les extensions ; sans lui, leurs commandes le disent.</summary>
    public IPont? Extensions { get; init; }

    public IAntiseche? Antiseche { get; init; }

    public IPressePapiers PressePapiers { get; init; } = new PressePapiersWindows();
    /// <summary>Temps laissé à l'application pour prendre l'image collée, avant Entrée et avant de remettre ce qui était copié.</summary>
    public int CollageMs { get; init; } = 1000;
    /// <summary>Une image à la fois : la seconde prendrait la première pour ce que l'utilisateur avait copié.</summary>
    private readonly SemaphoreSlim _collage = new(1);

    public event Action<Trace>? Trace;
    public event Action<string>? ProfilDemande;

    /// <summary>Faux si la touche était déjà enfoncée (répétition), vide, ou si sa suite n'est pas finie.</summary>
    public bool Enfoncer(string touche, Affectation? a, string libelle)
    {
        lock (_verrou)
        {
            if (!_enfoncees.Add(touche)) return false;
            if (_attentes.TryGetValue(touche, out var seconde))
            {
                // Le second appui, à temps.
                Oublier(touche, seconde);
                return Lancer(touche, seconde.Libelle, seconde.Double);
            }
            if (a is null || _enCours.ContainsKey(touche)) return false;
            if (!a.AvecGestes) return Lancer(touche, libelle, [.. a.Etapes]);
            var attente = _attentes[touche] = new Attente(libelle, a);
            // Sans appui long réglé, tenir la touche tient l'appui court : un klaxon doit rester possible.
            Apres(touche, attente, AppuiLongMs, () => Lancer(touche, libelle, attente.Long.Length > 0 ? attente.Long : attente.Court));
            return true;
        }
    }

    /// <summary>Sous le verrou. Faux si la touche n'a rien à faire, ou si sa suite précédente n'est pas finie.</summary>
    private bool Lancer(string touche, string libelle, Etape[] etapes)
    {
        if (etapes.Length == 0 || _enCours.ContainsKey(touche)) return false;
        var ex = new Execution();
        _enCours[touche] = ex;
        if (!_enfoncees.Contains(touche)) ex.Relachee.TrySetResult(); // l'appui court se décide une fois la touche levée
        ex.Tache = Task.Run(() => Derouler(touche, libelle, etapes, ex));
        return true;
    }

    /// <summary>Fait ceci à la fin du délai, sauf si un autre appui en a décidé autrement.</summary>
    private void Apres(string touche, Attente x, int ms, Action faire)
    {
        x.Delai = new();
        var arret = x.Delai.Token;
        _ = Task.Run(async () =>
        {
            try { await Task.Delay(ms, arret); } catch (OperationCanceledException) { return; }
            lock (_verrou)
            {
                if (arret.IsCancellationRequested || _attentes.GetValueOrDefault(touche) != x) return;
                Oublier(touche, x);
                faire();
            }
        });
    }

    private void Oublier(string touche, Attente x)
    {
        x.Delai.Cancel();
        _attentes.Remove(touche);
    }

    public void Relacher(string touche)
    {
        lock (_verrou)
        {
            _enfoncees.Remove(touche);
            if (_attentes.TryGetValue(touche, out var x) && !x.Relachee)
            {
                x.Relachee = true;
                x.Delai.Cancel();
                if (x.Double.Length > 0) Apres(touche, x, DoubleAppuiMs, () => Lancer(touche, x.Libelle, x.Court));
                else { Oublier(touche, x); Lancer(touche, x.Libelle, x.Court); }
                return;
            }
            if (_enCours.TryGetValue(touche, out var ex)) ex.Relachee.TrySetResult();
        }
    }

    /// <summary>Appui bref complet, pour le bouton « Essayer ».</summary>
    public async Task Essayer(string touche, Affectation a, string libelle)
    {
        Enfoncer(touche, a, libelle);
        await Task.Delay(DureeAppuiMs);
        Relacher(touche);
    }

    private async Task Derouler(string touche, string libelle, Etape[] etapes, Execution ex)
    {
        try
        {
            foreach (var e in etapes)
            {
                ex.Arret.Token.ThrowIfCancellationRequested();
                try
                {
                    var dit = await Executer(touche, libelle, e, ex);
                    Trace?.Invoke(new(DateTime.Now, libelle, dit is { Length: > 0 } ? dit : e.Resume, false));
                }
                catch (Exception err) when (err is not OperationCanceledException)
                {
                    // Une étape qui échoue n'empêche pas les suivantes, mais elle se dit.
                    Trace?.Invoke(new(DateTime.Now, libelle, TrF($"{e.Resume} : {PremiereLigne(err.Message)}"), true));
                }
            }
        }
        catch (OperationCanceledException) { }
        finally { lock (_verrou) _enCours.Remove(touche); }
    }

    private static string PremiereLigne(string m) => m.Split('\n')[0].Trim().TrimEnd('.');

    /// <returns>Ce qui s'est passé, quand on en sait plus que la demande.</returns>
    private async Task<string?> Executer(string touche, string libelle, Etape e, Execution ex)
    {
        switch (e)
        {
            case EtapeRaccourci r:
                if (r.Vk == 0 && r.Mods == 0) throw new InvalidOperationException(Tr("aucune touche choisie"));
                await Appuyer(Codes(r), r.Maintenir, ex);
                break;
            case EtapeTexte t:
                if (t.Texte == "") throw new InvalidOperationException(Tr("aucun texte écrit"));
                await Ecrire(t.Texte.ReplaceLineEndings("\n") + (t.Valider ? "\n" : ""), ex);
                break;
            case EtapeImage i:
                if (i.Fichier == "") throw new InvalidOperationException(Tr("aucun fichier choisi"));
                if (!File.Exists(i.Fichier)) throw new FileNotFoundException(Tr("fichier introuvable"));
                await Coller(i, ex);
                break;
            case EtapeJeu j:
                if (Logiciels.Trouver(j.Jeu) is not { } l) throw new InvalidOperationException(Tr("commande inconnue, reprenez son preset en ligne"));
                if (l.Trouver(j.Commande) is not { } commande) throw new InvalidOperationException(Tr("aucune commande choisie"));
                if (!JeuDevant(l)) throw new InvalidOperationException(TrF($"{l.Nom} n'est pas devant, rien n'a été envoyé"));
                var resolue = l.Resoudre(j);
                // Un jeu veut des touches tenues, comme sur un clavier ; un logiciel, un simple appui.
                await Appuyer(Codes(new EtapeRaccourci { Mods = resolue.Mods, Vk = resolue.Vk }), commande.Tenir || l.Lecteur is not null, ex);
                break;
            case EtapeExtension x:
                if (Extensions is null) throw new InvalidOperationException(Tr("les extensions ne sont pas disponibles"));
                return await Extensions.Executer(x.Extension, x.Commande, x.Valeur).WaitAsync(ex.Arret.Token);
            case EtapeMedia m:
                await Appuyer([CodeMedia(m.Commande)], false, ex);
                break;
            case EtapeSon s:
                if (s.Fichier == "") throw new InvalidOperationException(Tr("aucun fichier choisi"));
                if (!File.Exists(s.Fichier)) throw new FileNotFoundException(Tr("fichier introuvable"));
                mixeur.Jouer(touche + "|" + s.Fichier, s);
                break;
            case EtapeOuvrir o:
                if (o.Cible == "") throw new InvalidOperationException(Tr("rien à ouvrir"));
                lanceur.Ouvrir(o.Cible, o.Arguments);
                break;
            case EtapeCommande c:
                if (c.Ligne.Trim() == "") throw new InvalidOperationException(Tr("aucune commande écrite"));
                lanceur.Commander(c.Ligne, c.Montrer, echec => Trace?.Invoke(new(DateTime.Now, libelle, TrF($"{c.Resume} : {echec}"), true)));
                break;
            case EtapePause p:
                await Task.Delay(p.Millisecondes, ex.Arret.Token);
                break;
            case EtapeProfil p:
                ProfilDemande?.Invoke(p.Profil);
                break;
            case EtapeSilence:
                mixeur.ToutArreter();
                break;
            case EtapeAntiseche:
                if (Antiseche is not { } vue) break;
                var deja = vue.Visible;
                vue.Montrer();
                // Un appui bref la laisse, le suivant l'enlève ; tenue, elle part avec la touche.
                if (await Task.WhenAny(ex.Relachee.Task, Task.Delay(AppuiLongMs, ex.Arret.Token)) == ex.Relachee.Task) { if (deja) vue.Cacher(); break; }
                try { await ex.Relachee.Task.WaitAsync(ex.Arret.Token); } finally { vue.Cacher(); }
                break;
        }
        return null;
    }

    private async Task Ecrire(string texte, Execution ex)
    {
        for (var i = 0; i < texte.Length; i++)
        {
            // Une vraie touche, pour que « Entrée » valide un message et que « Tab » change de champ.
            if (texte[i] is '\n' or '\t') { await Appuyer([texte[i] == '\n' ? (ushort)0x0D : (ushort)0x09], false, ex); continue; }
            tenues.Ecrire(texte[i]);
            // Par petits paquets : certaines applications perdent des lettres quand tout arrive d'un bloc.
            if (i % 8 == 7) await Task.Delay(10, ex.Arret.Token);
        }
    }

    private async Task Coller(EtapeImage i, Execution ex)
    {
        await _collage.WaitAsync(ex.Arret.Token);
        try
        {
            var remettre = PressePapiers.Prendre(i.Fichier);
            try
            {
                await Appuyer([0xA2, 0x56], false, ex); // Ctrl + V
                await Task.Delay(CollageMs, ex.Arret.Token);
                if (i.Valider) await Appuyer([0x0D], false, ex);
            }
            finally { remettre(); }
        }
        finally { _collage.Release(); }
    }

    private async Task Appuyer(ushort[] codes, bool maintenir, Execution ex)
    {
        var faits = new Stack<ushort>();
        try
        {
            foreach (var c in codes) { tenues.Enfoncer(c); faits.Push(c); }
            await Task.Delay(DureeAppuiMs, ex.Arret.Token);
            if (maintenir) await ex.Relachee.Task.WaitAsync(ex.Arret.Token);
        }
        finally { while (faits.TryPop(out var c)) tenues.Relacher(c); }
    }

    public static ushort[] Codes(EtapeRaccourci r)
    {
        var l = new List<ushort>();
        if (r.Ctrl) l.Add(0xA2);
        if (r.Alt) l.Add(0xA4);
        if (r.Maj) l.Add(0xA0);
        if (r.Win) l.Add(0x5B);
        foreach (var vk in r.Suite.Prepend(r.Vk)) if (vk != 0 && !l.Contains(vk)) l.Add(vk);
        return [.. l];
    }

    public static ushort CodeMedia(CommandeMedia c) => c switch
    {
        CommandeMedia.LecturePause => 0xB3,
        CommandeMedia.Suivant => 0xB0,
        CommandeMedia.Precedent => 0xB1,
        CommandeMedia.Stop => 0xB2,
        CommandeMedia.VolumePlus => 0xAF,
        CommandeMedia.VolumeMoins => 0xAE,
        _ => 0xAD,
    };

    /// <summary>Changement de profil : lâche ce qui est tenu, sans interrompre les suites d'actions.</summary>
    public void LacherMaintiens()
    {
        lock (_verrou) foreach (var ex in _enCours.Values) ex.Relachee.TrySetResult();
    }

    /// <summary>Clavier débranché, rendu à Windows, ou fermeture : rien ne doit rester enfoncé.</summary>
    public void ToutRelacher()
    {
        Task[] taches;
        lock (_verrou)
        {
            _enfoncees.Clear();
            foreach (var (touche, x) in _attentes.ToList()) Oublier(touche, x);
            foreach (var ex in _enCours.Values) ex.Arret.Cancel();
            taches = [.. _enCours.Values.Select(e => e.Tache)];
        }
        // Chaque suite relâche ses propres touches en s'annulant ; le second passage est le filet.
        try { Task.WaitAll(taches, 500); } catch (AggregateException) { }
        tenues.ToutRelacher();
    }

    public void Dispose()
    {
        ToutRelacher();
        mixeur.Dispose();
        tenues.Dispose();
    }
}
