namespace GuardianGate.Service;

// The public half of the release signing key (base64 SubjectPublicKeyInfo, P-256). Written by
// `installer\new-signing-key.ps1`. While it is empty, every update is refused.
public static class UpdateKey
{
    public const string PublicKey = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEuLJMPruiSBkqoDcq0ah4oFY6adnYuFYKofehi396POzdQr3BAoO+q0L1DA90WyHvVQdytPYNTBn5SwFs5vDZoQ==";
}
