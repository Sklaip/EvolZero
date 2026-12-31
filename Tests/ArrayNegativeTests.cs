using Tests.Infrastructure;

namespace Tests;

/// <summary>
/// Негативные тесты массивов: массивы, требующие инициализации объекта
/// (не-base элементы или ссылочные элементы), должны отвергаться без инициализатора.
/// </summary>
public sealed class ArrayNegativeTests : IDisposable
{
	private readonly CompilerRunner _compiler = new();

	[Fact]
	public void InlineNonSimpleArrayWithoutInitializer_FailsWithCE0504()
	{
		TestAssertions.AssertCompilationFails(
			_compiler, "ArrayNegative", "CE0504_InlineNonSimpleArrayWithoutInitializer.cev",
			new ExpectedDiagnostic("CE0504", 9));
	}

	[Fact]
	public void MultidimensionalCellByCellInitialization_FailsWithCE0504()
	{
		TestAssertions.AssertCompilationFails(
			_compiler, "ArrayNegative", "CE0504_MultidimensionalCellByCellInitialization.cev",
			new ExpectedDiagnostic("CE0504", 15),
			new ExpectedDiagnostic("CE0301", 16));
	}

	[Fact]
	public void NewArrayOfRefsWithoutInitializer_FailsWithCE0504()
	{
		TestAssertions.AssertCompilationFails(
			_compiler, "ArrayNegative", "CE0504_NewArrayOfRefsWithoutInitializer.cev",
			new ExpectedDiagnostic("CE0504", 9));
	}

	[Fact]
	public void ArrayOfRefsToBaseArraysWithoutInitializer_FailsWithCE0504()
	{
		TestAssertions.AssertCompilationFails(
			_compiler, "ArrayNegative", "CE0504_ArrayOfRefsToBaseArraysWithoutInitializer.cev",
			new ExpectedDiagnostic("CE0504", 5),
			new ExpectedDiagnostic("CE0504", 6));
	}

	[Fact]
	public void NestedInnerArrayWithoutInitializer_FailsWithCE0504()
	{
		TestAssertions.AssertCompilationFails(
			_compiler, "ArrayNegative", "CE0504_NestedInnerArrayWithoutInitializer.cev",
			new ExpectedDiagnostic("CE0504", 11),
			new ExpectedDiagnostic("CE0504", 12));
	}

	[Fact]
	public void WrongInitializerSize_FailsWithCE0502()
	{
		TestAssertions.AssertCompilationFails(
			_compiler, "ArrayNegative", "CE0502_WrongInitializerSize.cev",
			new ExpectedDiagnostic("CE0502", 9));
	}

	public void Dispose()
	{
		_compiler.Dispose();
		GC.SuppressFinalize(this);
	}
}
