using System.Security.Claims;
using Pragmatic.TemplateApi.Integration.Tests.Infrastructure.Auth;

namespace Pragmatic.TemplateApi.Integration.Tests.Infrastructure;

public class TestUser
{
    public TestUser(string userName)
    {
        UserName = userName;
        SubjectId = $"test-subject-{userName}";
    }

    public string UserName { get; private set; }

    /// <summary>
    /// Stable OIDC 'sub' claim value for this user, mirroring what a real IdP would issue.
    /// </summary>
    public string SubjectId { get; private set; }

    public List<Claim> Claims { get; private set; } = new List<Claim>();

    public string? UserJwt { get; private set; }

    public void BuildJwt(PemCertificate certificate, string issuer)
    {
        var audience = TestConstants.Audience;
        var signingCertificate = certificate.ToX509Certificate2();

        if (Claims.All(c => c.Type != "sub"))
            Claims.Add(new Claim("sub", SubjectId));

        var accessTokenParameters = new AccessToken(audience, issuer, signingCertificate, Claims);
        UserJwt = accessTokenParameters.ToJwt();
    }
}
