using Tests.Infrastructure;

namespace Tests;

public sealed class ConstTests : IDisposable
{
	private readonly CompilerRunner _compiler = new();

	[Fact]
	public void Const_CompilesRunsAndPrintsExpectedOutput()
	{
		string exePath = _compiler.Compile("Const", ["ConstPositive.cev"]);

		string[] expectedLines =
		{
			"6 7",
			"3 3 6",
			"1",
			"1",
			"3",
		};

		TestAssertions.AssertOutputLines(exePath, _compiler.WorkDir, expectedLines);
	}

	[Fact]
	public void NonPrimitiveConst_FailsWithC001() =>
		TestAssertions.AssertCompilationFails(_compiler, "Const", "ConstC001_NonPrimitive.cev", "C001");

	[Fact]
	public void MissingInitializer_FailsWithC002() =>
		TestAssertions.AssertCompilationFails(_compiler, "Const", "ConstC002_MissingInit.cev", "C002");

	[Fact]
	public void AssignmentToConst_FailsWithC003() =>
		TestAssertions.AssertCompilationFails(_compiler, "Const", "ConstC003_Assignment.cev", "C003");

	[Fact]
	public void NonConstantInitializer_FailsWithC004() =>
		TestAssertions.AssertCompilationFails(_compiler, "Const", "ConstC004_NotConstant.cev", "C004");

	[Fact]
	public void NonConstantFieldInitializer_FailsWithC004() =>
		TestAssertions.AssertCompilationFails(_compiler, "Const", "ConstC004_FieldNotConstant.cev", "C004");

	[Fact]
	public void TypeMismatchInitializer_FailsWithC005() =>
		TestAssertions.AssertCompilationFails(_compiler, "Const", "ConstC005_TypeMismatch.cev", "C005");

	[Fact]
	public void NonConstantArraySize_FailsWithC006() =>
		TestAssertions.AssertCompilationFails(_compiler, "Const", "ConstC006_ArraySizeNotConst.cev", "C006");

	[Fact]
	public void NegativeConstArraySize_FailsWithC007() =>
		TestAssertions.AssertCompilationFails(_compiler, "Const", "ConstC007_NegativeArray.cev", "C007");

	public void Dispose()
	{
		_compiler.Dispose();
		GC.SuppressFinalize(this);
	}
}
