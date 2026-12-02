using JJ.JewelCad.Infrastructure.Logging;
using Xunit;

namespace JJ.JewelCad.Infrastructure.Tests;

public sealed class SensitiveDataRedactorTests
{
    private readonly SensitiveDataRedactor _redactor = new();

    [Fact]
    public void Redact_RemovesAuthorizationAndCredentialFieldsFromHeaderStyleText()
    {
        var result = _redactor.Redact("Authorization: Bearer token-value, password=secret-value");

        Assert.DoesNotContain("token-value", result, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-value", result, StringComparison.Ordinal);
        Assert.Contains("[REDACTED]", result, StringComparison.Ordinal);
    }

    [Fact]
    public void Redact_PreservesJsonShapeWhileMaskingQuotedSensitiveFields()
    {
        var result = _redactor.Redact("{\"password\":\"hunter2\",\"refresh_token\":\"refresh-value\"}");

        Assert.DoesNotContain("hunter2", result, StringComparison.Ordinal);
        Assert.DoesNotContain("refresh-value", result, StringComparison.Ordinal);
        Assert.Contains("\"password\":\"[REDACTED]\"", result, StringComparison.Ordinal);
    }

    [Fact]
    public void IsSensitiveKey_RecognizesCredentialAndDesignDataProperties()
    {
        Assert.True(_redactor.IsSensitiveKey("AccessToken"));
        Assert.True(_redactor.IsSensitiveKey("CustomerEmail"));
        Assert.True(_redactor.IsSensitiveKey("Prompt"));
        Assert.True(_redactor.IsSensitiveKey("GeometryX"));
        Assert.False(_redactor.IsSensitiveKey("StatusCode"));
    }
}
