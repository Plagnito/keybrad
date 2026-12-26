using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace KeyBrad.Relais;

/// <summary>Refus ou panne à dire à l'utilisateur, en une phrase.</summary>
public sealed class Echec(string raison) : Exception(raison);

/// <summary>Une application que l'on commande. Ce qui sort d'ici n'est que du texte à montrer.</summary>
public interface IApplication : IAsyncDisposable
{
    void Regler(int port, string secret);
    /// <summary>Se connecte, et dit à quoi.</summary>
    Task<string> Etat(CancellationToken arret);
    Task<string> Executer(string commande, string valeur, CancellationToken arret);
    Task<IReadOnlyList<string>> Choix(string commande, CancellationToken arret);
}

/// <summary>
/// Processus à part, sans droits d'administrateur. KeyBrad lui envoie des demandes, une par ligne ; il répond à chacune
/// et ne demande jamais rien. Il s'arrête quand KeyBrad s'en va.
/// </summary>
public static class Program
{
    private static readonly TimeSpan Delai = TimeSpan.FromSeconds(18); // moins que ce que KeyBrad attend, pour répondre avant lui

    public static async Task<int> Main(string[] args)
    {
        if (args is not [var id, var tube] || Creer(id) is not { } app) return 1;
        try { await Suivre(app, tube); return 0; }
        catch (Exception e) when (e is IOException or TimeoutException) { return 2; }
    }

    internal static IApplication? Creer(string id) => id switch { "obs" => new Obs(), "sillon" => new Sillon(), _ => null };

    internal static async Task Suivre(IApplication app, string tube)
    {
        await using var _ = app;
        await using var lien = new NamedPipeClientStream(".", tube, PipeDirection.InOut, PipeOptions.Asynchronous);
        await lien.ConnectAsync(5000);
        using var lit = new StreamReader(lien, new UTF8Encoding(false), false, 4096, true);
        await using var ecrit = new StreamWriter(lien, new UTF8Encoding(false), 4096, true) { AutoFlush = true, NewLine = "\n" };
        while (await lit.ReadLineAsync() is { } ligne) await ecrit.WriteLineAsync((await Repondre(app, ligne)).ToJsonString());
    }

    private static async Task<JsonObject> Repondre(IApplication app, string ligne)
    {
        var n = 0;
        try
        {
            var d = JsonNode.Parse(ligne)!.AsObject();
            string Texte(string nom) => (string?)d[nom] ?? "";
            n = (int?)d["n"] ?? 0;
            using var arret = new CancellationTokenSource(Delai);
            switch (Texte("fait"))
            {
                case "regler":
                    if (Texte("langue") is { Length: > 0 } langue) Langue.Choisir(langue);
                    app.Regler((int?)d["port"] ?? 0, Texte("secret"));
                    return Bien("");
                case "etat": return Bien(await app.Etat(arret.Token));
                case "executer": return Bien(await app.Executer(Texte("commande"), Texte("valeur"), arret.Token));
                case "choix":
                    var r = Bien("");
                    r["choix"] = new JsonArray([.. (await app.Choix(Texte("commande"), arret.Token)).Select(c => (JsonNode)c)]);
                    return r;
                default: return Mal(Tr("demande inconnue"));
            }
        }
        catch (Echec e) { return Mal(e.Message); }
        catch (OperationCanceledException) { return Mal(Tr("l'application met trop de temps à répondre")); }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException) { return Mal(Tr("demande ou réponse illisible")); }

        JsonObject Bien(string dit) => new() { ["n"] = n, ["ok"] = true, ["dit"] = dit };
        JsonObject Mal(string dit) => new() { ["n"] = n, ["ok"] = false, ["dit"] = dit };
    }
}
