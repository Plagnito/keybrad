namespace KeyBrad.Core;

public interface IMixeur : IDisposable
{
    void Jouer(string cle, EtapeSon son);
    void ToutArreter();
}

public sealed record Trace(DateTime Quand, string Touche, string Texte, bool Erreur);

/// <summary>Exécute ce qui est affecté aux touches. Ne connaît ni l'interface, ni le clavier réel.</summary>
public sealed class Moteur(TouchesTenues tenues, IMixeur mixeur, ILanceur lanceur) : IDisposable
{
    /// <summary>Durée d'un appui bref : assez longue pour qu'un jeu à 30 images/s la voie.</summary>
    public int DureeAppuiMs { get; init; } = 45;

    private sealed class Execution
    {
        public readonly CancellationTokenSource Arret = new();
        public readonly TaskCompletionSource Relachee = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task Tache = Task.CompletedTask;
    }

    private readonly object _verrou = new();
    private readonly HashSet<string> _enfoncees = [];
    private readonly Dictionary<string, Execution> _enCours = [];

    /// <summary>Le jeu doit être devant : ailleurs, ses touches s'écriraient dans un texte. Réglable pour les essais.</summary>
    public Func<Logiciel, bool> JeuDevant { get; init; } = x => x.Devant;

    /// <summary>Vers les extensions ; sans lui, leurs commandes le disent.</summary>
    public IPont? Extensions { get; init; }

    public event Action<Trace>? Trace;
    public event Action<string>? ProfilDemande;

    /// <summary>Faux si la touche était déjà enfoncée (répétition), vide, ou si sa suite n'est pas finie.</summary>
    public bool Enfoncer(string touche, Affectation? a, string libelle)
    {
        lock (_verrou)
        {
            if (!_enfoncees.Add(touche)) return false;
            if (a is null || a.Etapes.Count == 0 || _enCours.ContainsKey(touche)) return false;
            var etapes = a.Etapes.ToArray(); // copie : changer de profil pendant l'appui ne change rien à la suite en cours
            var ex = new Execution();
            _enCours[touche] = ex;
            ex.Tache = Task.Run(() => Derouler(touche, libelle, etapes, ex));
            return true;
        }
    }

    public void Relacher(string touche)
    {
        lock (_verrou)
        {
            _enfoncees.Remove(touche);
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
