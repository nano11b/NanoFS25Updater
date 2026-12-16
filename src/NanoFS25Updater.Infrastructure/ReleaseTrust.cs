namespace NanoFS25Updater.Infrastructure;

/// <summary>
/// Built-in Seven Labs application-update trust anchors shipped with the client.
/// </summary>
public static class ReleaseTrust
{
    public static readonly Uri DefaultManifest =
        new("https://updates.seven-labs.com/v1/channels/stable/latest.json");

    /// <summary>
    /// RSA-3072 SubjectPublicKeyInfo PEM used to verify signed release envelopes.
    /// </summary>
    public const string PublicKeyPem =
        """
        -----BEGIN PUBLIC KEY-----
        MIIBojANBgkqhkiG9w0BAQEFAAOCAY8AMIIBigKCAYEA5PkSGoXvpg57CgUIeXX/
        SOb/wLQvdIK3BUcEYCxrcmxh2amGvAzf5+9t5RhPC+kECHhnhOi8F/I68q3Pm07x
        +X1XKFdCF9Ju9iFo/R/d7bq5Gj5EB4MLeACXvaCfs3YbwMKO8CW+pBaICV/Tj4TK
        HmVozkPeF5ZLiXZm4csmfbf4/ygwwwEJJpbHAH6LjpqTpVp1wwTiqPJMOD6dF2R7
        XjmGe4U2InHgtwxjxUAFEeM5K0PxehlCx1GHaln5EoO6A6r2PF6EdvaL4Qf3wuZ2
        D0PxFK3av3syvD+yJ8N4ddpa0UBPuvIrzo6Rv33HkjRKWp1s1CLEWi9lnEZEy46z
        icbEoxto+15RjqK4rVp1bC7g2wb1NB7ic9awMtgwhkpAokNxif0OH1oWf0YuI8Rx
        TK58w0B3JoEA5L/3AsJHna8Yb1i5nY6Cw2IxNb3iAqGSO1QlnHIu5DkZSa20yFaq
        O0UGPTYmYFoDPvy9ePogEPuMUqRfJAWM9g9jO7VRpGTJAgMBAAE=
        -----END PUBLIC KEY-----
        """;
}
