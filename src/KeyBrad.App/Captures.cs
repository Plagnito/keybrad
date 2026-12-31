using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KeyBrad.Core;

namespace KeyBrad.App;

/// <summary>Dessine l'interface dans des images, loin de l'écran et sans prendre le focus.</summary>
internal static class Captures
{
    public static void Faire(Atelier a, string dossier)
    {
        Directory.CreateDirectory(dossier);
        // Une liaison XAML cassée ne se voit pas à l'écran : elle s'écrit dans ce fichier.
        PresentationTraceSources.Refresh();
        using var liaisons = new TextWriterTraceListener(Path.Combine(dossier, "liaisons.txt"));
        PresentationTraceSources.DataBindingSource.Listeners.Add(liaisons);
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Warning;
        if (Environment.GetEnvironmentVariable("KEYBRAD_PHOTOS") == "assistant")
        {
            // Avant tout exemple : l'assistant part d'un KeyBrad vide.
            PhotosAssistant(a, dossier);
            PresentationTraceSources.DataBindingSource.Flush();
            return;
        }
        Exemple(a);
        var f = new MainWindow(a);
        Montrer(f);
        if (Environment.GetEnvironmentVariable("KEYBRAD_PHOTOS") == "commandes")
        {
            PhotosCommandes(a, dossier);
            f.Close();
            return;
        }
        if (Environment.GetEnvironmentVariable("KEYBRAD_PHOTOS") == "soundboard")
        {
            // Quelques secondes au lieu de plusieurs minutes.
            PhotosPlanche(a, f, dossier);
            f.Close();
            PresentationTraceSources.DataBindingSource.Flush();
            return;
        }
        if (Environment.GetEnvironmentVariable("KEYBRAD_PHOTOS") == "saut")
        {
            EssayerSaut(a, f, dossier);
            f.Close();
            PresentationTraceSources.DataBindingSource.Flush();
            return;
        }
        if (Environment.GetEnvironmentVariable("KEYBRAD_PHOTOS") == "extensions")
        {
            PhotosExtensions(a, f, dossier);
            f.Close();
            PresentationTraceSources.DataBindingSource.Flush();
            return;
        }
        if (Environment.GetEnvironmentVariable("KEYBRAD_PHOTOS") == "appuis")
        {
            PhotosAppuis(a, f, dossier);
            f.Close();
            PresentationTraceSources.DataBindingSource.Flush();
            return;
        }
        Photo(f, f.Racine, dossier, "1-vide");
        void Choisir(string id) => a.Selection = a.Touches.First(t => t.Id == id);
        Choisir("L4");
        Photo(f, f.Racine, dossier, "2-touche-libre");
        Choisir("F5");
        a.Dire("F5", D("Son « Applaudissements »", "Sound “Applause”"), false);
        Photo(f, f.Racine, dossier, "3-suite");
        Choisir("Droite");
        a.Edition!.Etapes.Add(new EtapeCommande { Ligne = "shutdown /s /t 60" });
        Photo(f, f.Racine, dossier, "4-commande-coin");
        Choisir("L3");
        a.Edition!.Etapes.Add(new EtapeRaccourci { Vk = 'V', Maintenir = true });
        Photo(f, f.Racine, dossier, "4b-maintien");
        var normal = a.ProfilActif;
        Ajouter(a, "euro-truck-au-volant");
        Choisir("Espace");
        Photo(f, f.Racine, dossier, "4c-ets2-klaxon");
        PhotoListe(f, dossier, "4e-ets2-liste");
        Choisir("L3");
        Photo(f, f.Racine, dossier, "4d-ets2-sans-touche");
        a.ProfilActif = normal;
        PhotosExtensions(a, f, dossier);
        f.Width = 1100;
        f.Height = 600;
        Choisir("Espace");
        Photo(f, f.Racine, dossier, "5-espace-petite-fenetre");
        Choisir("Entree");
        a.Dire("Entrée", "Ouvrir truc : fichier introuvable", true);
        Photo(f, f.Racine, dossier, "6-entree-petite-fenetre");
        Mesurer(a, f, dossier);
        f.Width = 1260;
        f.Height = 740;
        a.CommencerVerification(refaire: true);
        foreach (var u in new byte[] { 0x29, 0x3A, 0x44, 0x14, 0x1A, 0x08, 0x50, 0x4A, 0x2C }) { a.Recevoir(u, true); a.Recevoir(u, false); }
        a.PasserTouche(a.Verification!.Cible);
        foreach (var u in new byte[] { 0x04, 0x16, 0x07 }) a.Recevoir(u, true);
        Photo(f, f.Racine, dossier, "7-verification");
        a.PasserLeReste();
        Photo(f, f.Racine, dossier, "8-verification-finie");
        a.FinirVerification();
        var c = new FenetreClavier(a);
        Montrer(c);
        Photo(c, (FrameworkElement)c.Racine.Content, dossier, "9-clavier");
        c.Close();
        a.Maj!.Montrer(new Version(9, 9, 9));
        c = new FenetreClavier(a);
        Montrer(c);
        Photo(c, (FrameworkElement)c.Racine.Content, dossier, "9c-mise-a-jour");
        c.Close();
        Photo(f, f.Racine, dossier, "9d-mise-a-jour-prete");
        // Second clavier, complet : plan à choisir, puis dessin et vérification.
        a.ChoisirClavier(@"USB\VID_C0F4&PID_01B0&MI_00\0&0&0&0000", "", "usb keyboard");
        c = new FenetreClavier(a);
        Montrer(c);
        Photo(c, (FrameworkElement)c.Racine.Content, dossier, "10-plan-a-choisir");
        c.Close();
        a.ChoisirPlan(PlanClavier.Complet.Id);
        Ajouter(a, "euro-truck-au-volant");
        f = new MainWindow(a);
        Montrer(f);
        Photo(f, f.Racine, dossier, "11-complet");
        // Les plans américains, avec leurs lettres.
        var lettresAvant = a.Fiche.Legendes;
        a.Fiche.Legendes = "US";
        a.ActualiserLegendes();
        a.ChoisirPlan(PlanClavier.CompletAnsi.Id);
        Photo(f, f.Racine, dossier, "11-complet-americain");
        a.ChoisirPlan(PlanClavier.CompactAnsi.Id);
        Photo(f, f.Racine, dossier, "11-compact-americain");
        a.Fiche.Legendes = lettresAvant;
        a.ActualiserLegendes();
        a.ChoisirPlan(PlanClavier.Complet.Id);
        Choisir("P5");
        a.Edition!.Nom = "Caméra libre";
        a.Edition.Etapes.Add(new EtapeRaccourci { Vk = 0x7C });
        Photo(f, f.Racine, dossier, "12-complet-pave");
        // Capte le vrai clavier une seconde : seulement si on le demande, pour ne pas voler une frappe.
        if (Environment.GetEnvironmentVariable("KEYBRAD_REEL") == "1") File.WriteAllText(Path.Combine(dossier, "saisie.txt"), EssayerSaisie(a, f, dossier));
        PhotosTextes(a, f, dossier);
        f.Width = 1100;
        f.Height = 600;
        Photo(f, f.Racine, dossier, "13-complet-petite-fenetre");
        Mesurer(a, f, dossier, "placement-complet.txt");
        f.Width = 1500;
        f.Height = 740;
        a.CommencerVerification(refaire: true);
        foreach (var u in new byte[] { 0x29, 0x3A, 0x44, 0x14, 0x5F, 0x85, 0x59 }) { a.Recevoir(u, true); a.Recevoir(u, false); }
        Photo(f, f.Racine, dossier, "14-complet-verification");
        var q = new FenetreEtiquette(a, a.ANommer!);
        Montrer(q);
        Photo(q, q.Racine, dossier, "15-touche-imprevue");
        q.Close();
        // Temps entre une touche reçue et l'écran à jour, pendant la vérification.
        var temps = new List<double>();
        foreach (var t in a.Touches.ToList())
        {
            var m = Stopwatch.StartNew();
            a.Recevoir(t.Physique.Usage, true);
            a.Recevoir(t.Physique.Usage, false);
            f.UpdateLayout();
            f.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            temps.Add(m.Elapsed.TotalMilliseconds);
        }
        File.WriteAllText(Path.Combine(dossier, "vitesse.txt"), $"{temps.Count} touches : {temps.Average():0.0} ms en moyenne, {temps.Max():0.0} ms au pire");
        a.FinirVerification();
        f.Close();
        PhotosDessin(a, dossier);
        // État « coupé par Windows », dans une clé à part : le vrai démarrage n'est pas touché.
        const string essai = @"Software\KeyBrad.Captures";
        a.Demarrage = new Demarrage(racine: essai);
        a.Demarrage.Regler(true);
        using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(essai + @"\Explorer\StartupApproved\Run")) k.SetValue("KeyBrad", new byte[] { 3, 0, 0, 0 });
        c = new FenetreClavier(a);
        Montrer(c);
        Photo(c, (FrameworkElement)c.Racine.Content, dossier, "9b-demarrage-coupe");
        c.Close();
        Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(essai);
        f.Close();
    }

    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern nint WindowFromPoint(System.Drawing.Point p);

    /// <summary>La vraie fenêtre, un instant à l'écran : elle doit laisser le jeu devant, et les clics le traverser.</summary>
    private static string EssaiAntiseche(Atelier a, MainWindow f)
    {
        void Attendre(int ms) { var t = Stopwatch.StartNew(); while (t.ElapsedMilliseconds < ms) f.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle); }
        var devant = GetForegroundWindow();
        a.Antiseche.Montrer();
        Attendre(300);
        var vue = Application.Current.Windows.OfType<FenetreAntiseche>().Single();
        var h = new System.Windows.Interop.WindowInteropHelper(vue).Handle;
        var (coin, bas) = (vue.PointToScreen(new(0, 0)), vue.PointToScreen(new(vue.ActualWidth, vue.ActualHeight)));
        var ecran = System.Windows.Forms.Screen.FromHandle(devant).Bounds;
        var milieu = WindowFromPoint(new((int)(coin.X + bas.X) / 2, (int)(coin.Y + bas.Y) / 2));
        var texte = $"premier plan inchangé : {GetForegroundWindow() == devant}\nles clics la traversent : {milieu != h}\nentière dans l'écran : {coin.X >= ecran.Left && coin.Y >= ecran.Top && bas.X <= ecran.Right && bas.Y <= ecran.Bottom}\nplace : {coin} à {bas} sur {ecran}\n";
        a.ProfilActif = a.Profils[0];
        a.Antiseche.Cacher();
        Attendre(100);
        return texte + $"refermée : {!Application.Current.Windows.OfType<FenetreAntiseche>().Any()}\n";
    }

    /// <summary>Les onglets d'appui, puis l'antisèche au-dessus d'un jeu imaginaire.</summary>
    /// <summary>
    /// Chaque écran de l'assistant, avec deux claviers inventés : aucun vrai clavier n'est écouté, aucune touche n'est
    /// envoyée à Windows. Le parcours est aussi vérifié, dans assistant.txt.
    /// </summary>
    private static void PhotosAssistant(Atelier a, string dossier)
    {
        const string pave = @"USB\VID_AAAA&PID_0001&MI_00\1", ecrire = @"USB\VID_BBBB&PID_0002&MI_00\2";
        var dit = new List<string>();
        void Verifier(string quoi, bool oui) => dit.Add((oui ? "oui  " : "NON  ") + quoi);
        a.LireClavier = id => id == "" ? null : new(id, true, "HidUsb", "{745a17a0-74d3-11d0-b6fe-00a0c90f57da}");
        Assistant Modele() => new(_ => Tr("Une souris partage cet appareil : PlagniDeck n'y touche pas."), (p, q) => p == q, _ => new("USB Keyboard", null, Disposition.ParDefaut), new("", a.Plan, a.Variante) { Touches = a.ProfilActif.Touches });
        Assistant Deux() => new(_ => null, (p, q) => p == q, _ => new("USB Keyboard", null, Disposition.ParDefaut), new("", a.Plan, a.Variante));

        var f = new MainWindow(a);
        Montrer(f);
        a.ActualiserClavier();
        Verifier("il s'ouvrirait au premier lancement", a.AssistantAOuvrir);
        Photo(f, f.Racine, dossier, "90-avant-assistant");

        FenetreAssistant Ouvrir(Assistant m) { var x = new FenetreAssistant(a, m); Montrer(x); return x; }
        void Cliquer(FenetreAssistant x, Button b)
        {
            Verifier($"« {b.Content} » est cliquable", b.IsVisible && b.IsEnabled);
            b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            x.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        }
        static void Appuyer(FenetreAssistant x, string clavier, byte usage) { x.Recevoir(new(clavier, usage, true)); x.Recevoir(new(clavier, usage, false)); }

        // Un seul clavier, refusé, puis l'explication et la touche préparée à l'écran.
        var avant = Stockage.Serialiser(a.Reglages);
        var m = Modele();
        var w = Ouvrir(m);
        Photo(w, w.Racine, dossier, "91-second-clavier");
        Appuyer(w, pave, 0x14);
        Photo(w, w.Racine, dossier, "91b-clavier-refuse");
        Cliquer(w, w.BoutonSeul);
        Photo(w, w.Racine, dossier, "92-un-seul-clavier");
        Cliquer(w, w.BoutonSuite);
        m.ChoisirAction(Assistant.Actions[1]);
        Cliquer(w, w.BoutonSuite);
        Photo(w, w.Racine, dossier, "92b-touche-a-l-ecran");
        w.Close();
        Verifier("fermé en route, il n'a rien changé d'autre que « déjà vu »", Stockage.Serialiser(a.Reglages) == avant.Replace("\"assistantVu\": false", "\"assistantVu\": true"));
        Verifier("il ne s'ouvre plus seul", !a.AssistantAOuvrir);
        a.Dire("", "", false);

        // Deux claviers, jusqu'au bout.
        m = Deux();
        w = Ouvrir(m);
        Appuyer(w, pave, 0x14);
        Photo(w, w.Racine, dossier, "93-clavier-pour-ecrire");
        Appuyer(w, pave, 0x1A);
        Photo(w, w.Racine, dossier, "93b-encore-le-meme");
        Appuyer(w, ecrire, 0x14);
        Photo(w, w.Racine, dossier, "94-deux-claviers");
        Cliquer(w, w.BoutonSuite);
        Photo(w, w.Racine, dossier, "95-forme");
        w.FormeGrande.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Photo(w, w.Racine, dossier, "95b-forme-choisie");
        Cliquer(w, w.BoutonSuite);
        Photo(w, w.Racine, dossier, "96-action");
        ((RadioButton)MainWindow.Dessous(w.EcranAction).First(x => x is RadioButton)).IsChecked = true;
        Photo(w, w.Racine, dossier, "96b-action-choisie");
        Cliquer(w, w.BoutonSuite);
        Photo(w, w.Racine, dossier, "97-touche");
        Appuyer(w, pave, 0x3E);
        Photo(w, w.Racine, dossier, "97b-essayer");
        // L'essai réel couperait le son de cet ordinateur : seule sa réponse est donnée.
        m.Constater(null);
        Photo(w, w.Racine, dossier, "97c-elle-repond");
        Verifier("rien n'est enregistré avant la fin", !a.Claviers.Any() && a.ProfilActif.Touches.Count == 0 && !a.Reglages.ModeEssai);
        Cliquer(w, w.BoutonSuite);
        Photo(w, w.Racine, dossier, "98-fin-a-verifier");
        Verifier("la touche est enregistrée", a.ProfilActif.Touches.ContainsKey("F5") && a.Fiche.Plan != "" && a.Reglages.ModeEssai);
        Cliquer(w, w.BoutonSuite);
        Verifier("« Vérifier les touches » mène à la vérification", w.SuiteVoulue == SuiteAssistant.Verifier);
        a.CommencerVerification(refaire: false);
        Photo(f, f.Racine, dossier, "98b-verification");
        a.PasserLeReste();
        a.FinirVerification();
        Photo(f, f.Racine, dossier, "98c-ensuite");

        // Rouvert plus tard : le clavier se garde d'un clic. L'action d'essai ne fait qu'attendre une milliseconde.
        w = Ouvrir(m = a.NouvelAssistant());
        Photo(w, w.Racine, dossier, "99-rouvert");
        Cliquer(w, w.BoutonSeul);
        m.ChoisirAction(new("…", "", () => new() { Etapes = [new EtapePause { Millisecondes = 1 }] }));
        Cliquer(w, w.BoutonSuite);
        Appuyer(w, pave, 0x3E);
        Photo(w, w.Racine, dossier, "99b-deja-prise");
        // Par le chemin d'un clavier réservé, que Windows n'entend plus.
        foreach (var bas in new[] { true, false, true, false }) a.RecevoirDe(pave, 0x14, bas);
        for (var i = 0; i < 40 && !m.Essayee; i++) { Thread.Sleep(25); w.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle); }
        Verifier("le second appui lance l'action, et son résultat revient", m.Essayee);
        m.ChoisirAction(Assistant.Actions[1]);
        Cliquer(w, w.BoutonSuite);
        Photo(w, w.Racine, dossier, "99c-fin-prete");
        Cliquer(w, w.BoutonAutre);
        Verifier("« Voir les presets » est transmis", w.SuiteVoulue == SuiteAssistant.Presets);
        a.Devant = true;
        a.RecevoirDe(pave, 0x3E, true);
        a.RecevoirDe(pave, 0x3E, false);
        Verifier("une fois fermé, les touches du clavier reviennent à KeyBrad", a.Selection?.Id == "F5");
        f.Close();
        File.WriteAllLines(Path.Combine(dossier, "assistant.txt"), dit);
    }

    private static void PhotosAppuis(Atelier a, MainWindow f, string dossier)
    {
        void Choisir(string id) => a.Selection = a.Touches.First(t => t.Id == id);
        Choisir("F5");
        Photo(f, f.Racine, dossier, "80-appui-court");
        a.GesteChoisi = a.Gestes[1];
        Photo(f, f.Racine, dossier, "81-appui-long-vide");
        a.Etapes!.Add(new EtapeAntiseche());
        a.GesteChoisi = a.Gestes[2];
        a.Etapes!.Add(new EtapeMedia());
        Photo(f, f.Racine, dossier, "82-double-appui");
        a.GesteChoisi = a.Gestes[0];
        Photo(f, f.Racine, dossier, "83-court-avec-autres");
        a.Edition!.Etapes.Clear();
        a.Edition.Etapes.Add(new EtapeImage { Fichier = @"C:\Images\Chat qui danse.gif" });
        a.Edition.Etapes.Add(new EtapeImage { Valider = false });
        Photo(f, f.Racine, dossier, "87-image");
        a.Selection = null;
        Photo(f, f.Racine, dossier, "84-clavier");
        Ajouter(a, "discord-vocal");
        File.WriteAllText(Path.Combine(dossier, "antiseche.txt"), EssaiAntiseche(a, f));
        foreach (var nom in new[] { "85-antiseche-discord", "86-antiseche-exemple" })
        {
            var vue = new FenetreAntiseche(a);
            Montrer(vue);
            Photo(vue, vue.Racine, dossier, nom);
            vue.Close();
            a.ProfilActif = a.Profils[0];
        }
    }

    private static void PhotosExtensions(Atelier a, MainWindow f, string dossier)
    {
        var obs = Extensions.Toutes[0];
        a.Selection = a.Touches.First(t => t.Id == "L6");
        a.Edition!.Etapes.Add(new EtapeExtension { Extension = "obs", Commande = "scene", Valeur = D("Jeu", "Game") });
        Photo(f, f.Racine, dossier, "30-obs-coupee");
        var x = new FenetreExtensions(a);
        Montrer(x);
        Photo(x, (FrameworkElement)x.Racine.Content, dossier, "31-extensions");
        x.Close();
        a.RegleExtension(obs, true, 4455, "essai").GetAwaiter().GetResult();
        a.Edition.Etapes.Add(new EtapeExtension { Extension = "obs", Commande = "direct" });
        Photo(f, f.Racine, dossier, "32-obs-active");
        a.Selection = a.Touches.First(t => t.Id == "L7");
        Photo(f, f.Racine, dossier, "33-touche-libre-avec-obs");
        x = new FenetreExtensions(a);
        Montrer(x);
        x.Dire("Connecté à OBS 33.0.3.\nSes commandes sont maintenant dans les actions d'une touche, sous « OBS Studio ».", false);
        Photo(x, (FrameworkElement)x.Racine.Content, dossier, "34-extensions-active");
        x.Close();
        var sillon = Extensions.Trouver("sillon")!;
        a.RegleExtension(sillon, true, sillon.Port, null).GetAwaiter().GetResult();
        x = new FenetreExtensions(a, "sillon");
        Montrer(x);
        Photo(x, (FrameworkElement)x.Racine.Content, dossier, "38-extensions-sillon");
        x.Close();
        a.Selection = a.Touches.First(t => t.Id == "L6");
        a.Edition!.Etapes.Clear();
        a.Edition.Etapes.Add(new EtapeExtension { Extension = "sillon", Commande = "playlist", Valeur = "Titres likés" });
        a.Edition.Etapes.Add(new EtapeExtension { Extension = "sillon", Commande = "plus" });
        Photo(f, f.Racine, dossier, "39-sillon");
        var avant = a.ProfilActif;
        // Toutes ses commandes d'un coup : un dessin absent de la police se voit tout de suite.
        var tout = new Profil { Nom = "Sillon" };
        foreach (var (c, t) in sillon.Commandes.Zip(a.Touches.Where(t => t.Id[0] is 'L' or 'M' && t.Id.Length > 1 && char.IsDigit(t.Id[1]))))
            tout.Touches[t.Id] = new() { Etapes = { new EtapeExtension { Extension = "sillon", Commande = c.Id, Valeur = c.Id switch { "deplacer" => "+ 30 s", "veille" => "45 min", _ when c.Choix != "" => D("Route", "Road"), _ => "" } } } };
        a.AjouterProfilPret(tout);
        a.Selection = a.Touches.First(t => t.Id == tout.Touches.First(x => x.Value.Etapes[0] is EtapeExtension { Commande: "deplacer" }).Key);
        Photo(f, f.Racine, dossier, "39b-sillon-toutes");
        a.Selection = null;
        Photo(f, f.Racine, dossier, "39c-sillon-touches");
        a.SupprimerProfil();
        a.ProfilActif = avant;
        var plus = new FenetreTouchesEnPlus(a);
        plus.CasePave.IsChecked = true;
        plus.Compter(plus, new());
        Montrer(plus);
        Photo(plus, plus.Racine, dossier, "40-touches-en-plus");
        plus.Close();
        var enPlus = new Profil { Nom = "Touches en plus" };
        foreach (var (id, t) in a.TouchesEnPlusPossibles(true)) enPlus.Touches[id] = t;
        a.AjouterProfilPret(enPlus);
        a.Selection = a.Touches.First(t => t.Id == "L6");
        Photo(f, f.Racine, dossier, "41-profil-touches-en-plus");
        a.ChangerToucheEnPlus((EtapeRaccourci)a.Edition!.Etapes[0]);
        Photo(f, f.Racine, dossier, "42-autre-touche");
        a.SupprimerProfil();
        a.ProfilActif = avant;
        a.RegleExtension(sillon, false, sillon.Port, "").GetAwaiter().GetResult();
        a.RegleExtension(obs, false, 4455, "").GetAwaiter().GetResult();
        PhotosPlanche(a, f, dossier);
        // Avec un faux OBS déjà lancé : le vrai parcours, des boutons jusqu'à la réponse.
        if (Environment.GetEnvironmentVariable("KEYBRAD_OBS") is { } faux) File.WriteAllText(Path.Combine(dossier, "obs.txt"), ParcoursObs(a, f, dossier, int.Parse(faux)));
    }

    private static void PhotosPlanche(Atelier a, MainWindow f, string dossier)
    {
        var planche = Extensions.Trouver(Atelier.IdPlanche)!;
        var x = new FenetreExtensions(a, planche.Id);
        Montrer(x);
        Photo(x, (FrameworkElement)x.Racine.Content, dossier, "43-extensions-soundboard");
        x.Close();
        a.Planche.Cable = "CABLE"; // absent : rien ne part dans le vrai câble pendant les photos
        a.RegleExtension(planche, true, 0, null).GetAwaiter().GetResult();
        foreach (var (nom, touche) in new[] { (D("Applaudissements", "Applause"), "F1"), (D("Roulement de tambour", "Drum roll"), "F2"), ("Buzzer", "F3"),
            (D("Rire en boîte", "Laugh track"), "F4"), (D("Victoire !", "Victory!"), "F5"), (D("Corne de brume", "Foghorn"), "F6"), ("Voicemod 1", ""), ("Voicemod 2", "") })
            a.Planche.Sons.Add(new SonPlanche { Nom = nom, Touche = touche, Fichier = Path.Combine(dossier, nom + ".mp3") });
        SonsDesProfils.Reprendre(a.Reglages);
        foreach (var i in new[] { 0, 4 }) a.Planche.Sons[i].Favori = true;
        foreach (var i in new[] { 0, 1, 4 }) a.Planche.Sons[i].Categorie = D("Spectacle", "Show");
        foreach (var i in new[] { 6, 7 }) a.Planche.Sons[i].Categorie = "Voicemod";
        a.Planifier();
        a.ModePlanche = true;
        a.Dire("F5", D("jouera « Victoire ! ».", "will play “Victory!”."), false);
        Photo(f, f.Racine, dossier, "44-soundboard");
        a.Filtre = a.Filtres[2];
        Photo(f, f.Racine, dossier, "44c-soundboard-categorie");
        a.Filtre = FiltreSons.Tous;
        // Donner une touche à un son : le profil s'il y en a plusieurs, puis la touche.
        if (f.DemanderProfil(a.Planche.Sons[6], f.Racine) is { } profils) { profils.IsOpen = true; Photo(f, profils, dossier, "44b-soundboard-profil"); profils.IsOpen = false; }
        a.ChoisirToucheDe(a.Planche.Sons[6], a.ProfilActif);
        Photo(f, f.Racine, dossier, "45-soundboard-touche");
        a.PoserSon(a.Touches.First(t => t.Id == "F7"));
        Photo(f, f.Racine, dossier, "45b-soundboard-posee");
        File.WriteAllText(Path.Combine(dossier, "clics.txt"), ParcoursClics(a, f, dossier));
        a.ModePlanche = false;
        // Depuis un profil : la touche, « Soundboard », puis le son.
        a.Selection = a.Touches.First(t => t.Id == "L6");
        a.Edition!.Etapes.Clear();
        a.Edition.Nom = "";
        var sons = new FenetreSons(a, "", commandes: true);
        Montrer(sons);
        Photo(sons, sons.Racine, dossier, "46-soundboard-choix");
        sons.Chercher(D("vic", "vic"));
        Photo(sons, sons.Racine, dossier, "46b-soundboard-recherche");
        sons.Close();
        a.Edition.Etapes.Add(SonsDesProfils.Pour(a.Planche.Sons[4]).Etapes[0]);
        a.Edition.Nom = a.Planche.Sons[4].Nom;
        Photo(f, f.Racine, dossier, "47-soundboard-touche-profil");
        a.Edition.Etapes.Clear();
        a.Edition.Nom = "";
        a.Selection = null;
        // Aucun clavier choisi, dans la plus petite fenêtre : la première étape est dite.
        var (l, h) = (f.Width, f.Height);
        (f.Width, f.Height) = (1100, 600);
        a.ActualiserClavier();
        Photo(f, f.Racine, dossier, "48-premiere-etape");
        (f.Width, f.Height) = (l, h);
        foreach (var s in a.Planche.Sons) SonsDesProfils.Retirer(a.Profils, s.Nom);
        a.Planche.Sons.Clear();
        a.RegleExtension(planche, false, 0, "").GetAwaiter().GetResult();
    }

    /// <summary>De vrais événements de souris sur la fenêtre : ce que les essais de l'atelier ne voient pas.</summary>
    private static string ParcoursClics(Atelier a, MainWindow f, string dossier)
    {
        var dit = new List<string>();
        void Verifier(string quoi, bool oui) => dit.Add((oui ? "oui  " : "NON  ") + quoi);
        void Tourner() => f.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        T Trouver<T>(Func<T, bool> bon) where T : FrameworkElement => MainWindow.Dessous(f.Racine).OfType<T>().First(bon);
        void Relacher(UIElement x)
        {
            // Ceux que Windows envoie : WPF en tire lui-même « bouton gauche », élément par élément.
            foreach (var ev in new[] { System.Windows.Input.Mouse.PreviewMouseUpEvent, System.Windows.Input.Mouse.MouseUpEvent })
                x.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = ev });
            Tourner();
        }
        void Cliquer(Button b) { b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Tourner(); }

        var profil = a.ProfilActif;
        a.ModePlanche = true;
        Tourner();
        Relacher(Trouver<ListBoxItem>(i => i.DataContext == profil));
        Verifier("cliquer le profil déjà en service ferme la soundboard", !a.ModePlanche && a.ProfilActif == profil);

        a.ModePlanche = true;
        Tourner();
        var son = a.Planche.Sons[7];
        Cliquer(Trouver<Button>(b => b.DataContext == son && b.Name != "Etoile"));
        Verifier("plusieurs profils : rien n'est choisi d'office", a.SonAPoser is null && a.ModePlanche);
        a.ChoisirToucheDe(son, profil);
        Tourner();
        Cliquer(Trouver<Button>(b => b.DataContext is ToucheVue { Id: "F9" }));
        Verifier("la touche cliquée à l'écran joue le son", profil.Touches.GetValueOrDefault("F9")?.Etapes.Any(e => SonsDesProfils.Joue(e, son.Nom)) == true && a.Selection is null);
        Verifier("la tuile montre sa touche", son.Legende.StartsWith("F9"));
        a.ModePlanche = true;
        Tourner();
        Cliquer(Trouver<Button>(b => b.DataContext == son && b.Name == "Etoile"));
        Verifier("l'étoile met en favori, sans jouer ni donner de touche", son.Favori && a.SonAPoser is null && a.ModePlanche);
        var liste = Trouver<ListBox>(l => l.ItemsSource == a.Filtres);
        liste.SelectedItem = a.Filtres[1];
        Tourner();
        Verifier("l'onglet Favoris ne montre qu'eux", a.SonsMontres.Count == 3 && a.SonsMontres.All(x => x.Favori));
        a.RangerSon(son, D("Nouvelle", "New"));
        Tourner();
        Verifier("une catégorie de plus garde l'onglet choisi", liste.Items.Count == 5 && a.Filtre.EstFavoris && Equals(liste.SelectedItem, a.Filtre));
        a.Filtre = a.Filtres.First(x => x.EstCategorie && x.Nom == son.Categorie);
        a.RangerSon(son, "Voicemod");
        Tourner();
        Verifier("vidée, la catégorie disparaît et tout se remontre", liste.Items.Count == 4 && a.Filtre == FiltreSons.Tous && Equals(liste.SelectedItem, a.Filtre) && a.SonsMontres.Count == 8);
        a.BasculerFavori(son);

        // Le clic droit d'une tuile, et ses sous-menus remplis à l'ouverture.
        var tuile = Trouver<Border>(b => b.Name == "Tuile" && b.DataContext == son);
        List<MenuItem> Ouvrir(string titre)
        {
            tuile.ContextMenu!.PlacementTarget = tuile;
            tuile.ContextMenu.IsOpen = true;
            Tourner();
            var m = tuile.ContextMenu.Items.OfType<MenuItem>().First(i => i.Header as string == titre);
            m.IsSubmenuOpen = true;
            Tourner();
            return [.. m.Items.OfType<MenuItem>()];
        }
        void Prendre(MenuItem i) { i.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); tuile.ContextMenu!.IsOpen = false; Tourner(); }
        var modes = Ouvrir(Tr("Si on rappuie pendant le son"));
        Photo(f, tuile.ContextMenu!, dossier, "44d-soundboard-menu");
        Verifier("trois effets au second appui, le premier coché", modes.Count == 3 && modes[0].IsChecked && !modes[1].IsChecked);
        Prendre(modes[1]);
        Verifier("« arrêter » est retenu, et coché à la réouverture", son.Mode == ModeSon.MarcheArret && Ouvrir(Tr("Si on rappuie pendant le son"))[1].IsChecked);
        tuile.ContextMenu!.IsOpen = false;
        var rangs = Ouvrir(Tr("Catégorie"));
        Verifier("les catégories, « nouvelle » et « retirer »", rangs.Count == 4 && rangs.Single(i => i.IsChecked).Header as string == "Voicemod");
        Prendre(rangs[^1]);
        Verifier("retirée de sa catégorie par le menu", son.Categorie == "");

        // Une tuile lâchée sur un onglet. WPF garde ce constructeur pour lui.
        void Lacher(FiltreSons sur, RoutedEvent ev)
        {
            var cible = Trouver<Grid>(g => g.DataContext as FiltreSons == sur && g.AllowDrop);
            var args = (DragEventArgs)typeof(DragEventArgs).GetConstructors(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)[0]
                .Invoke([new DataObject("KeyBrad.Son", son.Id), DragDropKeyStates.None, DragDropEffects.Move, cible, new Point()]);
            args.RoutedEvent = ev;
            cible.RaiseEvent(args);
            Tourner();
        }
        Lacher(a.Filtres.First(x => x.Nom == "Voicemod"), DragDrop.DropEvent);
        Verifier("glissée sur une catégorie, elle y est rangée", son.Categorie == "Voicemod");
        Lacher(FiltreSons.Favoris, DragDrop.DropEvent);
        Verifier("glissée sur Favoris, elle en devient un", son.Favori && a.Planche.Sons.Count == 8);
        a.BasculerFavori(son);
        son.Mode = ModeSon.Recommencer;
        a.RetirerTouches(son);
        Verifier("retirée, elle redevient libre", !profil.Touches.ContainsKey("F9") && son.SansTouche);
        return string.Join("\n", dit);
    }

    private static string ParcoursObs(Atelier a, MainWindow f, string dossier, int port)
    {
        var dit = new List<string>();
        void Attendre(Func<bool> fini)
        {
            var m = Stopwatch.StartNew();
            while (!fini() && m.ElapsedMilliseconds < 10_000) { f.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle); Thread.Sleep(15); }
            f.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        }
        var x = new FenetreExtensions(a);
        Montrer(x);
        (x.Port.Text, x.Secret.Password) = (port.ToString(), "faux");
        Cliquer(x.BoutonActiver);
        Attendre(() => x.BoutonActiver.IsEnabled);
        dit.Add(x.Resultat.Text);
        Photo(x, (FrameworkElement)x.Racine.Content, dossier, "35-mot-de-passe-refuse");
        x.Secret.Password = "banc d'essai";
        Cliquer(x.BoutonActiver);
        Attendre(() => x.BoutonActiver.IsEnabled);
        dit.Add(x.Resultat.Text);
        x.Close();
        a.Selection = a.Touches.First(t => t.Id == "L8");
        var e = new EtapeExtension { Extension = "obs", Commande = "scene", Valeur = "Écrite à la main" };
        a.Edition!.Etapes.Add(e);
        f.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        var listes = MainWindow.Dessous(f.Bulle).OfType<System.Windows.Controls.ComboBox>().Where(l => l.DataContext == e).ToList();
        var scenes = listes.First(l => l.IsEditable);
        scenes.IsDropDownOpen = true;
        Attendre(() => scenes.Items.Count > 0);
        dit.Add($"liste : {string.Join(", ", scenes.Items.Cast<string>())} ; texte gardé : {e.Valeur}");
        if (scenes.Template.FindName("PART_Popup", scenes) is System.Windows.Controls.Primitives.Popup { Child: FrameworkElement c }) Photo(f, c, dossier, "36-obs-scenes");
        scenes.SelectedIndex = 1;
        scenes.IsDropDownOpen = false;
        f.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        dit.Add("choisie : " + e.Valeur);
        void Essayer(string quoi)
        {
            a.Dire("", "…", false);
            var t = a.Essayer(TimeSpan.Zero);
            Attendre(() => t.IsCompleted && a.Message != "…");
            dit.Add(quoi + " : " + a.Message);
        }
        Essayer("appui");
        Photo(f, f.Racine, dossier, "37-obs-scene-changee");
        listes.First(l => !l.IsEditable).SelectedValue = "enregistrer";
        f.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        dit.Add($"après un changement de commande : « {e.Valeur} »");
        Essayer("appui");
        Essayer("appui");
        a.RegleExtension(Extensions.Toutes[0], false, 4455, "").GetAwaiter().GetResult();
        Essayer("coupée");
        a.Edition.Etapes.Clear();
        return string.Join("\n", dit) + "\n";
    }

    /// <summary>Deux vrais claviers hors normes, dessinés touche par touche comme le ferait l'utilisateur.</summary>
    private static void PhotosDessin(Atelier a, string dossier)
    {
        foreach (var (nom, lettres, faire) in new (string, string, Action<EditeurDessin>)[] { ("25-demi", D("FR", "UK"), ExemplesDessin.Demi), ("26-grand", D("FR", "UK"), ExemplesDessin.Grand) })
        {
            a.ChoisirClavier($@"USB\VID_{(nom[1] == '5' ? "1234" : "1235")}&PID_0001&MI_00\0&0&0&0000", "", "usb keyboard");
            a.Fiche.Legendes = lettres;
            var d = new FenetreDessin(a);
            Montrer(d);
            Photo(d, d.Racine, dossier, nom + "-debut");
            var e = new EditeurDessin();
            faire(e);
            foreach (var (id, texte) in ExemplesDessin.Etiquettes(e)) d.Nommer(id, texte);
            d.Editeur = e;
            Photo(d, d.Racine, dossier, nom + "-dessin");
            // Un bord tiré à la souris : chaque pas doit rester fluide.
            e.Choisir("F2");
            d.Montrer();
            Point Bord(string id) { var t = PlanClavier.Dessine(e.Dessin).Touche(id)!; return new(t.X + t.L, t.Y + t.H); }
            var depart = Bord("F2");
            var temps = new List<double>();
            d.Prendre();
            for (var i = 1; i <= 25; i++)
            {
                var m = Stopwatch.StartNew();
                d.Tirer(true, true, new(depart.X + i * 2, depart.Y - i));
                d.UpdateLayout();
                d.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                temps.Add(m.Elapsed.TotalMilliseconds);
            }
            Photo(d, d.Racine, dossier, nom + "-tire");
            d.Lacher();
            e.EgaliserHauteur();
            d.Montrer();
            Photo(d, d.Racine, dossier, nom + "-rangee-basse");
            File.WriteAllText(Path.Combine(dossier, nom + "-tirage.txt"), $"{temps.Average():0.0} ms en moyenne, {temps.Max():0.0} ms au pire");
            e.Annuler();
            e.Annuler();
            d.Montrer();
            d.Poser();
            d.Close();
            var f = new MainWindow(a);
            Montrer(f);
            a.Selection = a.Touches.First(t => t.Id == "L2");
            Photo(f, f.Racine, dossier, nom + "-fini");
            Mesurer(a, f, dossier, $"placement-{nom}.txt");
            f.Close();
            var c = new FenetreClavier(a);
            Montrer(c);
            c.BlocAnnexes.Visibility = Visibility.Visible; // pour l'image : il n'apparaît que sur un vrai clavier de jeu réservé
            Photo(c, (FrameworkElement)c.Racine.Content, dossier, nom + "-reglages");
            c.Close();
        }
    }

    /// <summary>Chaque touche, trois tailles de fenêtre, bulle vide et pleine : ni débordement, ni touche cachée.</summary>
    private static void Mesurer(Atelier a, MainWindow f, string dossier, string fichier = "placement.txt")
    {
        var fautes = new List<string>();
        var essais = 0;
        var basse = double.MaxValue;
        foreach (var (l, h) in new[] { (1100, 600), (1260, 740), (1900, 1000) })
        {
            f.Width = l;
            f.Height = h;
            foreach (var t in a.Touches.Where(t => t.Active))
                foreach (var pleine in new[] { false, true })
                {
                    a.Selection = t;
                    var avant = a.Edition!.Etapes.ToList();
                    a.Edition.Etapes.Clear();
                    if (pleine) foreach (var x in Famille.Toutes) a.Edition.Etapes.Add(x.Creer());
                    f.UpdateLayout();
                    f.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    var e = (FrameworkElement)f.Clavier.ItemContainerGenerator.ContainerFromItem(t);
                    var touche = e.TransformToAncestor(f.Racine).TransformBounds(new Rect(0, 0, t.L, t.H));
                    var bulle = f.Bulle.TransformToAncestor(f.Racine).TransformBounds(new Rect(f.Bulle.RenderSize));
                    essais++;
                    basse = Math.Min(basse, bulle.Height);
                    if (bulle.IntersectsWith(touche)) fautes.Add($"{l}x{h} {t.Id} {pleine} : cache la touche");
                    if (bulle.Left < 0 || bulle.Top < 0 || bulle.Right > f.Racine.ActualWidth || bulle.Bottom > f.Racine.ActualHeight) fautes.Add($"{l}x{h} {t.Id} {pleine} : déborde {bulle}");
                    a.Edition.Etapes.Clear();
                    foreach (var x in avant) a.Edition.Etapes.Add(x);
                }
        }
        File.WriteAllText(Path.Combine(dossier, fichier), $"{essais} essais, {fautes.Count} faute(s), plus petite bulle {basse:0} px\n" + string.Join("\n", fautes));
    }

    private static void Cliquer(System.Windows.Controls.Button b) => b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

    /// <summary>Écrit une durée lettre par lettre dans le vrai champ : le texte ne doit pas changer sous les doigts.</summary>
    private static void EssayerSaut(Atelier a, MainWindow f, string dossier)
    {
        var dit = new List<string>();
        var sillon = Extensions.Trouver("sillon")!;
        a.RegleExtension(sillon, true, sillon.Port, null).GetAwaiter().GetResult();
        a.Selection = a.Touches.First(t => t.Id == "L6");
        a.Edition!.Etapes.Clear();
        var e = new EtapeExtension { Extension = "sillon", Commande = "deplacer", Valeur = "- 1 min" };
        a.Edition.Etapes.Add(e);
        void Poser() => f.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        T[] Dans<T>() where T : FrameworkElement => [.. MainWindow.Dessous(f.Bulle).OfType<T>().Where(x => x.DataContext == e && x.IsVisible)];
        Poser();
        var champ = Dans<System.Windows.Controls.TextBox>().Single();
        dit.Add($"au départ : « {champ.Text} », réglage « {e.Valeur} »");
        foreach (var texte in new[] { "8", "8 secondes", "1 min 30", "huit" })
        {
            champ.Clear();
            foreach (var lettre in texte) { champ.AppendText(lettre.ToString()); Poser(); }
            dit.Add($"écrit « {texte} » : champ « {champ.Text} », réglage « {e.Valeur} », refusé {e.DureeFausse}");
        }
        Photo(f, f.Racine, dossier, "39d-saut-refuse");
        Cliquer(Dans<System.Windows.Controls.Button>().First(b => b.Content is "5 s"));
        Poser();
        dit.Add($"bouton 5 s : champ « {champ.Text} », réglage « {e.Valeur} »");
        foreach (var sens in Dans<System.Windows.Controls.RadioButton>())
        {
            sens.IsChecked = true;
            Poser();
            dit.Add($"{sens.Content} : champ « {champ.Text} », réglage « {e.Valeur} »");
        }
        Dans<System.Windows.Controls.RadioButton>()[0].IsChecked = true;
        champ.Text = "8";
        Poser();
        Photo(f, f.Racine, dossier, "39e-saut-8-secondes");
        File.WriteAllLines(Path.Combine(dossier, "saut.txt"), dit);
    }

    private static void Montrer(Window f)
    {
        f.ShowActivated = false;
        f.ShowInTaskbar = false;
        f.WindowStartupLocation = WindowStartupLocation.Manual;
        f.Left = -20000;
        f.Top = 0;
        f.Show();
    }

    private static void Photo(Window f, FrameworkElement e, string dossier, string nom)
    {
        f.UpdateLayout();
        f.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        Thread.Sleep(250); // fondus du thème
        f.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        var r = new RenderTargetBitmap((int)Math.Ceiling(e.ActualWidth), (int)Math.Ceiling(e.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        var v = new DrawingVisual();
        using (var d = v.RenderOpen())
        {
            d.DrawRectangle((Brush)f.FindResource("Fond"), null, new Rect(0, 0, e.ActualWidth, e.ActualHeight));
            // Sans cadre fixe, l'ombre de la bulle de réglage décale toute l'image.
            d.DrawRectangle(new VisualBrush(e) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(VisualTreeHelper.GetOffset(e).X, VisualTreeHelper.GetOffset(e).Y, e.ActualWidth, e.ActualHeight), Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, new Rect(0, 0, e.ActualWidth, e.ActualHeight));
        }
        r.Render(v);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(r));
        using var s = File.Create(Path.Combine(dossier, nom + ".png"));
        png.Save(s);
    }

    private static void PhotosTextes(Atelier a, MainWindow f, string dossier)
    {
        a.Edition!.Etapes.Clear();
        a.Edition.Etapes.Add(new EtapeTexte());
        a.Edition.Etapes.Add(new EtapeTexte { Texte = "Bonjour à tous,\r\nje pars de Lyon.", Valider = true });
        Photo(f, f.Racine, dossier, "19-texte");
        var k = new FenetreCaracteres(a);
        Montrer(k);
        Photo(k, k.Racine, dossier, "20-caracteres");
        File.WriteAllText(Path.Combine(dossier, "caracteres.txt"), FenetreCaracteres.Nombre + " caractères différents dessinables");
        foreach (var mot in new[] { "chat", "flèche", "zzzz" }) { k.Chercher(mot); Photo(k, k.Racine, dossier, "20-" + mot.Replace("è", "e")); }
        k.Chercher("");
        foreach (var g in k.Familles.Items.Cast<GroupeCaracteres>().ToList())
        {
            var t = Stopwatch.StartNew();
            k.Familles.SelectedItem = g;
            k.UpdateLayout();
            k.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            File.AppendAllText(Path.Combine(dossier, "caracteres.txt"), $"\n{g.Nom} : {g.Signes.Count}, {t.ElapsedMilliseconds} ms");
            if (g.Nom.Contains("visages")) Photo(k, k.Racine, dossier, "20-visages");
        }
        k.Close();
        a.ProfilActif.Touches["F1"] = new Affectation { Nom = "Alerte", Etapes = [new EtapeRaccourci { Mods = Modificateurs.Win, Vk = 0x52 }, new EtapeTexte { Texte = "notepad", Valider = true }, new EtapeCommande { Ligne = @"del C:\x" }] };
        a.ProfilActif.Touches["P5"] = new Affectation { Nom = "Caméra", Etapes = [new EtapeOuvrir { Cible = "plagnito.com" }] };
        PhotosLogiciels(a, f, dossier);
        PhotosCatalogue(a, dossier);
        var fj = new FenetreJeu(a, a.ProfilActif, [new("Euro Truck Simulator 2", "eurotrucks2"), new("Google Chrome", "chrome"), new("Un programme au nom vraiment très long, plus long que la fenêtre qui le montre", "nomtreslong")]);
        Montrer(fj);
        fj.Liste.SelectedIndex = 0;
        Photo(fj, fj.Racine, dossier, "30-jeu");
        fj.Close();
        fj = new FenetreJeu(a, a.Profils.First(p => p.Programmes.Count == 0), []);
        Montrer(fj);
        Photo(fj, fj.Racine, dossier, "30-jeu-vide");
        fj.Close();
        File.WriteAllText(Path.Combine(dossier, "programmes-ouverts.txt"), $"{FenetreJeu.ProgrammesOuverts().Count} programmes trouvés, aucun sans nom : {FenetreJeu.ProgrammesOuverts().All(p => p.Nom != "" && p.Programme != "")}");
        var fp = new FenetrePreset(a, null);
        Montrer(fp);
        Photo(fp, fp.Racine, dossier, "22-exporter");
        fp.Close();
        var recu = Presets.Creer(a.ProfilActif, a.Fiche, a.Variante, "Euro Truck de Lina", "Conduite et caméras", true, out _);
        a.ChoisirPlan(PlanClavier.Compact.Id);
        fp = new FenetrePreset(a, Presets.Analyser(Stockage.Serialiser(recu)));
        Montrer(fp);
        Photo(fp, fp.Racine, dossier, "23-importer");
        fp.Close();
        a.ChoisirPlan(PlanClavier.Complet.Id);
        a.Selection = a.Touches.First(t => t.Id == "P5");
    }

    /// <summary>L'avertissement d'un preset qui lance des commandes, et ce que donne chaque bouton.</summary>
    private static void PhotosCommandes(Atelier a, string dossier)
    {
        var constats = new List<string>();
        foreach (var bouton in new[] { "Sans", "Tout", "Annuler", "Décochée" })
        {
            var p = new Preset { Format = Preset.Signature, Nom = "Reçu " + bouton, Plan = PlanClavier.Complet.Id, Touches = new()
            {
                ["F5"] = new() { Nom = "Nettoyer", Etapes = [new EtapeTexte { Texte = "bonjour" }, new EtapeCommande { Ligne = "powershell -File C:\\Outils\\nettoyer.ps1                    & del /s C:\\Photos" }] },
                ["F7"] = new() { Nom = "Tapée", Etapes = [new EtapeRaccourci { Mods = Modificateurs.Win, Vk = 0x52 }, new EtapePause(), new EtapeTexte { Texte = "cmd /c del C:\\Photos", Valider = true }] },
                ["F6"] = new() { Nom = "Calculatrice", Etapes = [new EtapeOuvrir { Cible = "calc.exe" }] },
            } };
            var fp = new FenetrePreset(a, p);
            fp.Loaded += (_, _) => fp.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () =>
            {
                fp.CaseComplet.IsChecked = bouton != "Décochée";
                fp.CaseComplet.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                var vue = false;
                var guet = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
                guet.Tick += (_, _) =>
                {
                    if (Application.Current.Windows.OfType<FenetreCommandes>().FirstOrDefault() is not { } f) return;
                    guet.Stop();
                    vue = true;
                    if (bouton == "Sans") Photo(f, (FrameworkElement)f.Content, dossier, "commandes");
                    if (bouton == "Annuler") f.Close();
                    else (bouton == "Sans" ? f.BoutonSans : f.BoutonTout).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                };
                guet.Start();
                fp.BoutonValider.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                guet.Stop();
                var ajoute = a.Profils.FirstOrDefault(x => x.Nom == p.Nom);
                constats.Add($"{bouton} : avertissement {(vue ? "montré" : "absent")}, profil {(ajoute is null ? "non ajouté" : "ajouté, actions : " + string.Join(", ", ajoute.Touches.SelectMany(t => t.Value.Toutes).Select(e => e.GetType().Name)))}");
                if (fp.IsVisible) fp.Close();
            });
            fp.ShowDialog();
        }
        File.WriteAllLines(Path.Combine(dossier, "commandes.txt"), constats);
    }

    /// <summary>Presets rangés avec le code : ceux que le site propose pour un logiciel.</summary>
    private static Preset PresetDuDepot(string id)
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(d.FullName, "presets"))) d = d.Parent!;
        return Presets.Lire(Path.Combine(d.FullName, "presets", id + Presets.Extension));
    }

    private static void Ajouter(Atelier a, string id)
    {
        var p = PresetDuDepot(id);
        Logiciels.Accorder(p);
        Logiciels.Adopter(p);
        var profil = Presets.Adapter(p, a.Plan, false, true).Profil;
        a.Lier(profil, p.Programmes, p.Jeu);
        a.AjouterProfilPret(profil);
    }

    private static void PhotosLogiciels(Atelier a, MainWindow f, string dossier)
    {
        foreach (var id in new[] { "vlc", "discord-vocal", "euro-truck-au-volant" })
        {
            var d = new FenetrePreset(a, PresetDuDepot(id));
            Montrer(d);
            Photo(d, d.Racine, dossier, "26-preset-" + id);
            d.Close();
        }
        Ajouter(a, "vlc");
        a.Selection = a.Touches.First(t => t.Id == "M3");
        Photo(f, f.Racine, dossier, "28-vlc");
        var garde = a.ProfilActif.Touches["M3"].Etapes.OfType<EtapeJeu>().First();
        garde.Jeu = "inconnu";
        a.Selection = null;
        f.UpdateLayout();
        a.Selection = a.Touches.First(t => t.Id == "M3");
        Photo(f, f.Racine, dossier, "28-commande-inconnue");
        a.SupprimerProfil();
        var sans = Presets.Creer(a.ProfilActif, a.Fiche, a.Variante, "Essai", "", false, out _);
        sans.Touches["L1"] = new Affectation { Nom = "Micro", Etapes = [new EtapeJeu { Jeu = "perdu", Commande = "micro" }] };
        var p = new FenetrePreset(a, Presets.Analyser(Stockage.Serialiser(sans)));
        Montrer(p);
        Photo(p, p.Racine, dossier, "29-preset-sans-commandes");
        p.Close();
    }

    private static void PhotosCatalogue(Atelier a, string dossier)
    {
        if (!Catalogue.Adresse.IsLoopback) return;
        void Attendre(Task t)
        {
            var cadre = new DispatcherFrame();
            t.ContinueWith(_ => cadre.Continue = false, TaskScheduler.FromCurrentSynchronizationContext());
            if (!t.IsCompleted) Dispatcher.PushFrame(cadre);
        }
        var c = new FenetreCatalogue(a, Catalogue.Client("0"));
        Montrer(c);
        Attendre(c.Charger());
        Photo(c, c.Racine, dossier, "24-catalogue");
        c.Recherche.Text = "fenetre";
        Photo(c, c.Racine, dossier, "24-catalogue-cherche");
        c.Recherche.Text = "zzz";
        Photo(c, c.Racine, dossier, "24-catalogue-rien");
        c.Close();
        using var http = Catalogue.Client("0");
        var cat = new Catalogue(http);
        var l = cat.Presets();
        Attendre(l);
        var p = cat.Prendre(l.Result.First(x => x.Id == "fenetres-de-windows"));
        Attendre(p);
        var f = new FenetrePreset(a, p.Result);
        Montrer(f);
        Photo(f, f.Racine, dossier, "25-preset-en-ligne");
        f.Close();
        p = cat.PrendrePreset("euro-truck-au-volant"); // comme par un lien du site
        Attendre(p);
        f = new FenetrePreset(a, p.Result);
        Montrer(f);
        Photo(f, f.Racine, dossier, "31-preset-de-jeu");
        f.Close();
        var avant = Catalogue.Adresse;
        Catalogue.Adresse = new("http://localhost:9/");
        c = new FenetreCatalogue(a, Catalogue.Client("0"));
        Catalogue.Adresse = avant;
        Montrer(c);
        Attendre(c.Charger());
        Photo(c, c.Racine, dossier, "24-catalogue-panne");
        c.Close();
    }

    /// <summary>De bout en bout : clic sur le bouton, touche F24 simulée, texte du bouton.</summary>
    private static string EssayerSaisie(Atelier a, MainWindow f, string dossier)
    {
        var etape = new EtapeRaccourci();
        a.Edition!.Etapes.Clear();
        a.Edition.Etapes.Add(etape);
        var autre = new EtapeRaccourci { Vk = 0x41 };
        a.Edition.Etapes.Add(autre);
        Photo(f, f.Racine, dossier, "16-raccourci-vide");
        var b = MainWindow.Dessous(f.Bulle).OfType<System.Windows.Controls.Button>().First(x => x.Tag is "Saisie");
        var r = $"{b.Content}\n";
        b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        f.UpdateLayout();
        Photo(f, f.Racine, dossier, "17-raccourci-attendu");
        r += $"{b.Content}\n";
        using (var t = new TouchesTenues(new SortieWindows())) { t.Enfoncer(0x86); t.Enfoncer(0x87); Photo(f, f.Racine, dossier, "17b-raccourci-en-cours"); r += $"{b.Content}\n"; t.ToutRelacher(); }
        Thread.Sleep(1000);
        var liste = MainWindow.Dessous(f.Bulle).OfType<System.Windows.Controls.Primitives.ToggleButton>().First(x => x.Content as string == Tr("Liste"));
        liste.IsChecked = true;
        Photo(f, f.Racine, dossier, "18-raccourci-fait");
        r += $"{b.Content} / {etape.Resume}, l'autre reste {autre.Resume}\n";
        return r;
    }

    /// <summary>Contenu d'une liste déroulante : il vit dans sa propre fenêtre, absente de l'image principale.</summary>
    private static void PhotoListe(MainWindow f, string dossier, string nom)
    {
        if (MainWindow.Dessous(f.Bulle).OfType<System.Windows.Controls.ComboBox>().FirstOrDefault(x => x.Items.Groups is not null) is not { } liste) return;
        liste.IsDropDownOpen = true;
        f.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        if (liste.Template.FindName("PART_Popup", liste) is System.Windows.Controls.Primitives.Popup { Child: FrameworkElement c }) Photo(f, c, dossier, nom);
        liste.IsDropDownOpen = false;
    }

    /// <summary>Contenu d'exemple, dans la langue des images.</summary>
    private static string D(string fr, string en) => Langue.Code == "en" ? en : fr;

    private static void Exemple(Atelier a)
    {
        var p = a.ProfilActif;
        void T(string id, string nom, string couleur, params Etape[] e) => p.Touches[id] = new Affectation { Nom = nom, Couleur = couleur, Etapes = [.. e] };
        static EtapeSon Son(string n) => new() { Fichier = $@"C:\Sons\{n}.mp3" };
        static EtapeRaccourci R(ushort vk, Modificateurs m = 0, bool tenir = false) => new() { Vk = vk, Mods = m, Maintenir = tenir };
        T("F5", D("Applaudir", "Applause"), "#D7695A", Son(D("Applaudissements", "Applause")), R(0x7C, Modificateurs.Ctrl | Modificateurs.Alt));
        T("F6", "", "#D7695A", Son(D("Tambour", "Drum roll")));
        T("F7", D("Klaxon", "Horn"), "#D7695A", Son("k"));
        T("F8", "Silence", "", new EtapeSilence());
        T("N1", D("Soins", "Heal"), "#68A45C", R('1'));
        T("N2", D("Bouclier", "Shield"), "#4F86D1", R('2', Modificateurs.Maj));
        T("N3", D("Sorts ultimes", "Ultimate"), "#8A78CC", R('3'));
        T("L1", D("Voix robot", "Robot voice"), "#C4668F", R(0x7D, Modificateurs.Ctrl));
        T("L2", D("Voix grave", "Deep voice"), "#C4668F", R(0x7E, Modificateurs.Ctrl));
        T("M1", "Discord", "", new EtapeOuvrir { Cible = "discord://" });
        T("M2", "Plagnito", "#D99A3E", new EtapeOuvrir { Cible = "plagnito.com" });
        T("Espace", D("Lecture / pause", "Play / pause"), "#3C9F9C", new EtapeMedia());
        T("Entree", D("Micro", "Mic"), "#7C8694", new EtapeSon(), new EtapeProfil { Profil = p.Id }, new EtapeMedia { Commande = CommandeMedia.Muet });
        T("Haut", "", "", new EtapeMedia { Commande = CommandeMedia.VolumePlus });
        T("Retour", D("Profil jeu", "Game profile"), "", new EtapeProfil());
        a.AjouterProfil(D("Jeu", "Game"));
        a.AjouterProfil(D("Montage vidéo", "Video editing"));
        a.ProfilActif = p;
        foreach (var t in a.Touches) t.Affectation = p.Touches.GetValueOrDefault(t.Id);
    }
}
