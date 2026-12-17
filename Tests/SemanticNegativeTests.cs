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

	[Fact]
	public void UnknownLifetimeArgInCtor_FailsWithM006()
	{
		TestAssertions.AssertCompilationFails(
			_compiler, "SemanticNegative", "M006_UnknownLifetimeArgCtor.cev", new ExpectedDiagnostic("M006", 12));
	}

	[Fact]
	public void UnknownLifetimeArgInFunction_FailsWithM006()
	{
		TestAssertions.AssertCompilationFails(
			_compiler, "SemanticNegative", "M006_UnknownLifetimeArgFunc.cev", new ExpectedDiagnostic("M006", 3));
	}

	[Fact]
	public void ConflictingLifetime_FailsWithM007()
	{
		TestAssertions.AssertCompilationFails(
			_compiler, "SemanticNegative", "M007_ConflictingLifetime.cev", new ExpectedDiagnostic("M007", 5));
	}

	[Fact]
	public void DuplicateLifetime_FailsWithM007()
	{
		TestAssertions.AssertCompilationFails(
			_compiler, "SemanticNegative", "M007_DuplicateLifetime.cev", new ExpectedDiagnostic("M007", 5));
	}

	[Fact]
	public void SelfLifetime_FailsWithM007()
	{
		TestAssertions.AssertCompilationFails(
			_compiler, "SemanticNegative", "M007_SelfLifetime.cev", new ExpectedDiagnostic("M007", 5));
	}

	[Fact]
	public void ThisInFreeFunction_FailsWithM008()
	{
		TestAssertions.AssertCompilationFails(
			_compiler, "SemanticNegative", "M008_ThisInFreeFunction.cev", new ExpectedDiagnostic("M008", 3));
	}

	[Fact]
	public void ReturnInVoidFunction_FailsWithM009()
	{
		TestAssertions.AssertCompilationFails(
			_compiler, "SemanticNegative", "M009_ReturnInVoidFunction.cev", new ExpectedDiagnostic("M009", 3));
	}

	[Fact]
	public void ReturnInVoidMethod_FailsWithM009()
	{
		TestAssertions.AssertCompilationFails(
			_compiler, "SemanticNegative", "M009_ReturnInVoidMethod.cev", new ExpectedDiagnostic("M009", 5));
	}

	[Fact]
	public void ReturnInConstructor_FailsWithM009()
	{
		TestAssertions.AssertCompilationFails(
			_compiler, "SemanticNegative", "M009_ReturnInConstructor.cev", new ExpectedDiagnostic("M009", 5));
	}

	[Fact]
	public void FloatBitwise_FailsWithCE0201()
	{
		TestAssertions.AssertCompilationFails(
			_compiler, "SemanticNegative", "CE0201_FloatBitwise.cev", new ExpectedDiagnostic("CE0201", 7));
	}

	[Fact]
	public void FloatArithmeticWithBool_FailsWithCE0201()
	{
		TestAssertions.AssertCompilationFails(
			_compiler, "SemanticNegative", "CE0201_FloatArithmeticWithBool.cev", new ExpectedDiagnostic("CE0201", 7));
	}

	[Fact]
	public void FloatCompareWithBool_FailsWithCE0201()
	{
		TestAssertions.AssertCompilationFails(
			_compiler, "SemanticNegative", "CE0201_FloatCompareWithBool.cev", new ExpectedDiagnostic("CE0201", 7));
	}

	[Fact]
	public void CastDoubleToBool_FailsWithCE0204()
	{
		TestAssertions.AssertCompilationFails(
			_compiler, "SemanticNegative", "CE0204_CastDoubleToBool.cev", new ExpectedDiagnostic("CE0204", 6));
	}

	[Fact]
	public void IntPlusFloatLossy_FailsWithCE0201()
	{
		TestAssertions.AssertCompilationFails(
			_compiler, "SemanticNegative", "CE0201_IntPlusFloatLossy.cev", new ExpectedDiagnostic("CE0201", 7));
	}

	[Fact]
	public void LongPlusDoubleLossy_FailsWithCE0201()
	{
		TestAssertions.AssertCompilationFails(
			_compiler, "SemanticNegative", "CE0201_LongPlusDoubleLossy.cev", new ExpectedDiagnostic("CE0201", 7));
	}

	[Fact]
	public void ULongPlusLong_FailsWithCE0201()
	{
		TestAssertions.AssertCompilationFails(
			_compiler, "SemanticNegative", "CE0201_ULongPlusLong.cev", new ExpectedDiagnostic("CE0201", 7));
	}

	[Fact]
	public void AssignIntToFloatLossy_FailsWithCE0201()
	{
		TestAssertions.AssertCompilationFails(
			_compiler, "SemanticNegative", "CE0301_AssignIntToFloatLossy.cev", new ExpectedDiagnostic("CE0201", 6));
	}

	[Fact]
	public void AssignLongToDoubleLossy_FailsWithCE0201()
	{
		TestAssertions.AssertCompilationFails(
			_compiler, "SemanticNegative", "CE0301_AssignLongToDoubleLossy.cev", new ExpectedDiagnostic("CE0201", 6));
	}

	[Fact]
	public void AssignDoubleToFloat_FailsWithCE0201()
	{
		TestAssertions.AssertCompilationFails(
			_compiler, "SemanticNegative", "CE0301_AssignDoubleToFloat.cev", new ExpectedDiagnostic("CE0201", 6));
	}

	[Fact]
	public void UnsafeFunctionCallOutsideUnsafe_FailsWithCE0112()
	{
		TestAssertions.AssertCompilationFails(
			_compiler, "SemanticNegative", "CE0112_UnsafeFunctionOutsideUnsafe.cev", new ExpectedDiagnostic("CE0112", 10));
	}

	[Fact]
	public void UnsafeMethodCallOutsideUnsafe_FailsWithCE0112()
	{
		TestAssertions.AssertCompilationFails(
			_compiler, "SemanticNegative", "CE0112_UnsafeMethodOutsideUnsafe.cev", new ExpectedDiagnostic("CE0112", 14));
	}

	[Fact]
	public void UnsafeField_FailsWithM010()
	{
		TestAssertions.AssertCompilationFails(
			_compiler, "SemanticNegative", "M010_UnsafeField.cev", new ExpectedDiagnostic("M010", 5));
	}

	[Fact]
	public void UnsafeConstructor_FailsWithM010()
	{
		TestAssertions.AssertCompilationFails(
			_compiler, "SemanticNegative", "M010_UnsafeConstructor.cev", new ExpectedDiagnostic("M010", 5));
	}

	[Fact]
	public void UnsafeDestructor_FailsWithM010()
	{
		TestAssertions.AssertCompilationFails(
			_compiler, "SemanticNegative", "M010_UnsafeDestructor.cev", new ExpectedDiagnostic("M010", 5));
	}

	public void Dispose() => _compiler.Dispose();
}
