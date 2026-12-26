using Tests.Infrastructure;

namespace Tests;

/// <summary>
/// Проверка field-initializer'ов и обязательной инициализации refo/ref-полей
/// к выходу из конструктора.
///
/// Инициализатор поля компилируется в неявные присваивания в начале каждого
/// конструктора класса (а для класса без явного конструктора — в синтезированный
/// конструктор по умолчанию), после чего тело конструктора может переопределить
/// значение. Любое refo/ref-поле, не инициализированное к выходу из конструктора,
/// отвергается на слое BasicSemanticsValidator с кодом CE0302.
/// </summary>
public sealed class ClassFieldInitializerTests : IDisposable
{
	private readonly CompilerRunner _compiler = new();

	[Fact]
	public void FieldInitializers_CompileRunsAndPrintExpectedOutput()
	{
		string exePath = _compiler.Compile("ClassFieldInitializer", ["ClassFieldInitializers.cev"]);

		string[] expectedLines =
		{
			"10",  // Config.A — из инициализатора
			"30",  // Config.B — 25 + 5
			"40",  // Config.D — A + B (ссылается на другие поля)
			"87",  // Config.Sum() — 10 + 30 + 7 + 40
			"100", // Point.X — конструктор переопределяет инициализатор X = 1
			"2",   // Point.Y — инициализатор, не тронутый конструктором
			"10",  // Holder.Cfg.A — refo-поле, инициализированное new
			"42",  // Implicit.V — класс без явного конструктора
		};

		TestAssertions.AssertOutputLines(exePath, _compiler.WorkDir, expectedLines);
	}

	[Fact]
	public void MissingRefField_ScanFailsWithDolbaeb()
	{
		// refo-поле (владеющая ссылка) обязано быть инициализировано в конструкторе.
		TestAssertions.AssertCompilationFails(
			_compiler, "ClassFieldInitializer", "ClassFieldInit_MissingRefField.cev", "CE0302");
	}

	[Fact]
	public void MissingRefbField_FailsWithDolbaeb()
	{
		// ref-поле (заимствованная ссылка) тоже обязано быть инициализировано.
		TestAssertions.AssertCompilationFails(
			_compiler, "ClassFieldInitializer", "ClassFieldInit_MissingRefbField.cev", "CE0302");
	}

	[Fact]
	public void MissingRefField_WithoutExplicitCtor_FailsWithDolbaeb()
	{
		// Класс без явного конструктора: проверка идёт по синтезированному конструктору.
		TestAssertions.AssertCompilationFails(
			_compiler, "ClassFieldInitializer", "ClassFieldInit_MissingRefFieldImplicit.cev", "CE0302");
	}

	[Fact]
	public void GenericFieldInitializers_CompileRunsAndPrintExpectedOutput()
	{
		string exePath = _compiler.Compile("ClassFieldInitializer", ["ClassFieldInit_GenericField.cev"]);

		string[] expectedLines = { "7", "13" };

		TestAssertions.AssertOutputLines(exePath, _compiler.WorkDir, expectedLines);
	}

	[Fact]
	public void GenericFieldInitializer_TypeMismatch_FailsWithCE0201()
	{
		TestAssertions.AssertCompilationFails(
			_compiler, "ClassFieldInitializer", "ClassFieldInit_GenericFieldMismatch.cev",
			new ExpectedDiagnostic("CE0201", 19));
	}

	public void Dispose()
	{
		_compiler.Dispose();
		GC.SuppressFinalize(this);
	}
}
