using Ocria.NET.Documents;
using Ocria.NET.Onnx;
using Xunit;

namespace Ocria.NET.UnitTests;

public sealed class ContractBoundaryTests
{
    private static readonly string[] ForbiddenDependencyFragments =
    [
        "DocumentExtract",
        "OpenAI",
        "Anthropic",
        "SemanticKernel",
        "LangChain",
        "Ollama",
        "Python"
    ];

    [Fact]
    public void CoreContractsAssembly_HasNoForbiddenOrImplementationReferences()
    {
        var referencedNames = typeof(IOcriaParser).Assembly
            .GetReferencedAssemblies()
            .Select(static assemblyName => assemblyName.Name ?? string.Empty)
            .ToArray();

        Assert.DoesNotContain(referencedNames, static name => name.Equals("Ocria.NET.Onnx", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(referencedNames, static name => name.Equals("Ocria.NET.Documents", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(referencedNames, static name => name.Equals("Ocria.NET.Cli", StringComparison.OrdinalIgnoreCase));

        foreach (var fragment in ForbiddenDependencyFragments)
        {
            Assert.DoesNotContain(referencedNames, name => name.Contains(fragment, StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public void ImplementationModules_ReferenceCoreAndStayDecoupledFromEachOther()
    {
        var onnxRefs = typeof(OcriaOnnxModule).Assembly
            .GetReferencedAssemblies()
            .Select(static a => a.Name ?? string.Empty)
            .ToArray();

        var documentsRefs = typeof(OcriaDocumentsModule).Assembly
            .GetReferencedAssemblies()
            .Select(static a => a.Name ?? string.Empty)
            .ToArray();

        Assert.DoesNotContain(onnxRefs, static name => name.Equals("Ocria.NET.Documents", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(documentsRefs, static name => name.Equals("Ocria.NET.Onnx", StringComparison.OrdinalIgnoreCase));

        foreach (var fragment in ForbiddenDependencyFragments)
        {
            Assert.DoesNotContain(onnxRefs, name => name.Contains(fragment, StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(documentsRefs, name => name.Contains(fragment, StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public void ParserInterface_DefinesExpectedAsyncContract()
    {
        var method = typeof(IOcriaParser).GetMethod(nameof(IOcriaParser.ParseAsync));

        Assert.NotNull(method);
        Assert.Equal(typeof(Task<DocumentParseResult>), method.ReturnType);

        var parameters = method.GetParameters();
        Assert.Equal(3, parameters.Length);
        Assert.Equal(typeof(Stream), parameters[0].ParameterType);
        Assert.Equal(typeof(DocumentInputOptions), parameters[1].ParameterType);
        Assert.Equal(typeof(CancellationToken), parameters[2].ParameterType);
        Assert.True(parameters[2].HasDefaultValue);
    }

    [Fact]
    public void SdkMetadata_DeclaresStandaloneOcriaIdentity()
    {
        Assert.Equal("Ocria.NET", OcriaSdkInfo.SdkName);
        Assert.Equal("OCRia-nano-1", OcriaSdkInfo.TargetModelFamily);
        Assert.Equal("Ocria.NET.Onnx", OcriaOnnxModule.ModuleName);
        Assert.Equal("Ocria.NET.Documents", OcriaDocumentsModule.ModuleName);
    }
}
