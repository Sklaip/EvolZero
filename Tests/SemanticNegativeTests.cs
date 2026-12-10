using Tests.Infrastructure;

namespace Tests;

public sealed class SemanticNegativeTests : IDisposable
{
	private readonly CompilerRunner _compiler = new();

	[Fact]
	public void DuplicateConstructor_FailsWithM002()
	{
		TestAssertions.AssertCompilationFails(
			_compiler, "SemanticNegative", "M002_DuplicateConstructor.cev", new ExpectedDiagnostic("M002", 11));
	}

	[Fact]
	public void DuplicateMethod_FailsWithM003()
	{
		TestAssertions.AssertCompilationFails(
			_compiler, "SemanticNegative", "M003_DuplicateMethod.cev", new ExpectedDiagnostic("M003", 9));
	}

	[Fact]
	public void DuplicateFunction_FailsWithM004()
	{
		TestAssertions.AssertCompilationFails(
			_compiler, "SemanticNegative", "M004_DuplicateFunction.cev", new ExpectedDiagnostic("M004", 8));
	}

	public void Dispose() => _compiler.Dispose();
}
