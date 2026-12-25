using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using GuardianGate.Service;

// new-key [folder]                 makes the P-256 signing key: the private key goes password-protected into
//                                  the folder (never inside the repository), the public key into service/UpdateKey.cs
// sign <exe> <version> <key.pem>   writes <exe>.sig and checks it with the key in service/UpdateKey.cs
// The password is read without echo; when input is redirected it is read from the first lines of input.
const string KeyFile = "guardiangate-signing.pem";

try
{
    return args.FirstOrDefault() switch
    {
        "new-key" => NewKey(args.Length > 1 ? args[1] : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "GuardianGate-signing")),
        "sign" when args.Length == 4 => Sign(args[1], args[2], args[3]),
        _ => Usage(),
    };
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or ArgumentException or FormatException)
{
    Console.Error.WriteLine("Error: " + ex.Message);
    return 1;
}

static int Usage()
{
    Console.Error.WriteLine("Usage:\n  ReleaseSigner new-key [folder]\n  ReleaseSigner sign <GuardianGate-Setup.exe> <version> <key.pem>");
    return 2;
}

static int NewKey(string folder)
{
    var repo = RepoRoot();
    folder = Path.GetFullPath(folder);
    if (IsInside(folder, repo)) { Console.Error.WriteLine($"Refused: {folder} is inside the repository. Keep the private key outside it."); return 1; }
    var pemPath = Path.Combine(folder, KeyFile);
    if (File.Exists(pemPath)) { Console.Error.WriteLine($"Refused: {pemPath} already exists. Move it away first; a new key cannot sign for PCs that know the old one."); return 1; }

    var password = Password("New password for the signing key: ");
    if (password.Length < 12) { Console.Error.WriteLine("The password needs at least 12 characters."); return 1; }
    if (Password("The same password again: ") != password) { Console.Error.WriteLine("The passwords differ."); return 1; }

    using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    var pem = key.ExportEncryptedPkcs8PrivateKeyPem(password,
        new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 600_000));
    Directory.CreateDirectory(folder);
    File.WriteAllText(pemPath, pem);
    var pub = Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());

    var keyCs = Path.Combine(repo, "service", "UpdateKey.cs");
    var text = File.ReadAllText(keyCs);
    var updated = Regex.Replace(text, "PublicKey = \"[^\"]*\";", $"PublicKey = \"{pub}\";");
    if (updated == text && !text.Contains(pub)) throw new IOException("service/UpdateKey.cs has no PublicKey line");
    File.WriteAllText(keyCs, updated);

    Console.WriteLine($"Private key: {pemPath}");
    Console.WriteLine("Back it up offline with its password. Whoever has both can sign updates for every PC.");
    Console.WriteLine($"Public key (written into service/UpdateKey.cs, commit that file): {pub}");
    return 0;
}

static int Sign(string exe, string versionText, string pemPath)
{
    var version = Version.Parse(versionText.TrimStart('v', 'V'));
    string sha;
    using (var f = File.OpenRead(exe)) sha = Convert.ToHexString(SHA256.HashData(f)).ToLowerInvariant();

    using var key = ECDsa.Create();
    key.ImportFromEncryptedPem(File.ReadAllText(pemPath), Password("Password of the signing key: "));
    var sig = Convert.ToBase64String(key.SignData(Encoding.UTF8.GetBytes(UpdateSignature.Message(version, sha)),
        HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence));

    var builtIn = BuiltInKey(RepoRoot());
    if (!UpdateSignature.Verify(builtIn, version, sha, sig))
    {
        Console.Error.WriteLine(builtIn.Length == 0
            ? "service/UpdateKey.cs has no public key yet: run new-key first and build with it."
            : "This key is not the one in service/UpdateKey.cs: PCs would refuse this signature.");
        return 1;
    }
    File.WriteAllText(exe + ".sig", sig + "\n");
    Console.WriteLine($"Signed {Path.GetFileName(exe)} {version} sha256 {sha}");
    Console.WriteLine($"Upload {exe}.sig to the release next to the setup file.");
    return 0;
}

static string BuiltInKey(string repo)
{
    var m = Regex.Match(File.ReadAllText(Path.Combine(repo, "service", "UpdateKey.cs")), "PublicKey = \"([^\"]*)\";");
    return m.Success ? m.Groups[1].Value : "";
}

static string RepoRoot()
{
    foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        for (var d = new DirectoryInfo(start); d != null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "service", "UpdateKey.cs"))) return d.FullName;
    throw new IOException("Run this inside the GuardianGate repository (service/UpdateKey.cs not found).");
}

static bool IsInside(string path, string root)
{
    var r = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
    return (path.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar).StartsWith(r, StringComparison.OrdinalIgnoreCase);
}

static string Password(string prompt)
{
    Console.Error.Write(prompt);
    if (Console.IsInputRedirected) { var line = Console.ReadLine() ?? ""; Console.Error.WriteLine(); return line; }
    var sb = new StringBuilder();
    while (true)
    {
        var k = Console.ReadKey(intercept: true);
        if (k.Key == ConsoleKey.Enter) break;
        if (k.Key == ConsoleKey.Backspace) { if (sb.Length > 0) sb.Length--; continue; }
        if (!char.IsControl(k.KeyChar)) sb.Append(k.KeyChar);
    }
    Console.Error.WriteLine();
    return sb.ToString();
}
