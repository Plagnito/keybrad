using System.Security.Cryptography;
using System.Text;

namespace KeyBrad.App;

/// <summary>Mots de passe chiffrés par Windows : illisibles depuis un autre compte, ou si le fichier de réglages est copié ailleurs.</summary>
public static class Secrets
{
    private static readonly byte[] Usage = "KeyBrad.extension"u8.ToArray();

    public static string Fermer(string clair) => clair == "" ? "" : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(clair), Usage, DataProtectionScope.CurrentUser));

    /// <summary>Vide si ce compte ne peut pas le lire : l'application dira qu'il manque.</summary>
    public static string Ouvrir(string ferme)
    {
        if (string.IsNullOrEmpty(ferme)) return "";
        try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(ferme), Usage, DataProtectionScope.CurrentUser)); }
        catch (Exception e) when (e is CryptographicException or FormatException) { return ""; }
    }
}
