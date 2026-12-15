using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Nciskve.Models;

namespace Nciskve.Services;

public sealed class EcpAuthenticationService
{
    private static readonly Regex IdentifierPattern =
        new(@"(?:IIN|BIN)[^0-9]*(\d{12})", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly EcpOptions _options;

    public EcpAuthenticationService(IOptions<EcpOptions> options)
    {
        _options = options.Value;
    }

    public EcpVerificationResult Verify(byte[] challenge, string signatureBase64)
    {
        if (challenge.Length != 32)
            throw new InvalidOperationException("Некорректный одноразовый запрос авторизации.");
        if (string.IsNullOrWhiteSpace(signatureBase64))
            throw new InvalidOperationException("Подпись ЭЦП не получена.");

        byte[] signature;
        try
        {
            signature = Convert.FromBase64String(signatureBase64);
        }
        catch (FormatException)
        {
            throw new InvalidOperationException("Подпись ЭЦП имеет неверный формат.");
        }

        SignedCms signedCms;
        try
        {
            signedCms = new SignedCms(new ContentInfo(challenge), detached: true);
            signedCms.Decode(signature);
            signedCms.CheckSignature(verifySignatureOnly: true);
        }
        catch (CryptographicException exception)
        {
            throw new InvalidOperationException("Подпись ЭЦП не прошла проверку.", exception);
        }

        if (!signedCms.ContentInfo.Content.SequenceEqual(challenge))
            throw new InvalidOperationException("Подпись была создана для другого запроса.");
        if (signedCms.SignerInfos.Count == 0)
            throw new InvalidOperationException("Подпись не содержит подписанта.");

        var signer = signedCms.SignerInfos[0].Certificate
            ?? throw new InvalidOperationException("Сертификат подписанта отсутствует в подписи.");
        ValidateCertificate(signer, signedCms.Certificates);

        var identifier = GetIdentifier(signer);
        var account = _options.Accounts.FirstOrDefault(item =>
            string.Equals(item.Identifier, identifier, StringComparison.OrdinalIgnoreCase));
        if (account is null)
            throw new InvalidOperationException(
                "Сертификат не привязан к аккаунту. Обратитесь к администратору системы.");
        if (!Enum.TryParse<AccountRole>(account.Role, ignoreCase: true, out var role))
            throw new InvalidOperationException("Для аккаунта задана неизвестная роль.");

        return new EcpVerificationResult(
            identifier,
            account.Name,
            role,
            signer.Subject);
    }

    private void ValidateCertificate(X509Certificate2 certificate, X509Certificate2Collection certificates)
    {
        var now = DateTime.Now;
        if (now < certificate.NotBefore || now > certificate.NotAfter)
            throw new InvalidOperationException("Сертификат ЭЦП истёк или ещё не действителен.");

        if (certificate.Extensions.OfType<X509KeyUsageExtension>().FirstOrDefault() is
            { } keyUsage &&
            (keyUsage.KeyUsages & (X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation)) == 0)
        {
            throw new InvalidOperationException("Сертификат не предназначен для электронной подписи.");
        }

        using var chain = new X509Chain();
        chain.ChainPolicy.RevocationMode = X509RevocationMode.Online;
        chain.ChainPolicy.RevocationFlag = X509RevocationFlag.ExcludeRoot;
        chain.ChainPolicy.VerificationTime = now;
        chain.ChainPolicy.ExtraStore.AddRange(certificates);

        if (_options.TrustedRootCertificates.Count > 0)
        {
            chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
            foreach (var root in _options.TrustedRootCertificates)
            {
                if (string.IsNullOrWhiteSpace(root))
                    continue;
                chain.ChainPolicy.CustomTrustStore.Add(ParseCertificate(root));
            }
        }

        if (!chain.Build(certificate))
        {
            var details = string.Join("; ", chain.ChainStatus.Select(item => item.StatusInformation.Trim()));
            throw new InvalidOperationException($"Цепочка доверия сертификата ЭЦП не прошла проверку: {details}");
        }
    }

    private static string GetIdentifier(X509Certificate2 certificate)
    {
        var candidate = $"{certificate.Subject}\n{certificate.GetNameInfo(X509NameType.SimpleName, false)}";
        var match = IdentifierPattern.Match(candidate);
        if (!match.Success)
            throw new InvalidOperationException("ИИН или БИН не найден в сертификате ЭЦП.");
        return match.Groups[1].Value;
    }

    private static X509Certificate2 ParseCertificate(string value)
    {
        var pem = value.Trim();
        if (pem.Contains("-----BEGIN CERTIFICATE-----", StringComparison.Ordinal))
        {
            var start = pem.IndexOf("-----BEGIN CERTIFICATE-----", StringComparison.Ordinal)
                + "-----BEGIN CERTIFICATE-----".Length;
            var end = pem.IndexOf("-----END CERTIFICATE-----", start, StringComparison.Ordinal);
            pem = pem[start..end];
            return X509Certificate2.CreateFromPem(pem);
        }

        return new X509Certificate2(Convert.FromBase64String(pem));
    }
}
