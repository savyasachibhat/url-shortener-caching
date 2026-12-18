using UrlShortener.Api.Common;
using Xunit;

namespace UrlShortener.Tests.Unit;

public class CodeGeneratorTests
{
    [Fact]
    public void Generate_ProducesSevenCharacterCode()
    {
        var code = CodeGenerator.Generate();

        Assert.Equal(7, code.Length);
    }

    [Fact]
    public void Generate_OnlyUsesAlphanumericCharacters()
    {
        var code = CodeGenerator.Generate();

        Assert.Matches("^[A-Za-z0-9]+$", code);
    }

    [Fact]
    public void Generate_ProducesDifferentCodesAcrossCalls()
    {
        var codes = Enumerable.Range(0, 20).Select(_ => CodeGenerator.Generate()).ToList();

        Assert.Equal(codes.Count, codes.Distinct().Count());
    }
}
