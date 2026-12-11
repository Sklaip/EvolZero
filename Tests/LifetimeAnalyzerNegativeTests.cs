using Tests.Infrastructure;

namespace Tests;

/// <summary>
/// Негативные тесты анализа времён жизни. Проверяют, что компилятор отвергает
/// программу с ожидаемым кодом ошибки LT00X и НЕ создаёт исполняемый файл.
///
/// Если компилятор падает в служебное исключение (NotImplementedException),
/// сообщения об ошибках компилятора не будет — проверка кода LT00X провалится,
/// и тест явно укажет на сломанный путь в анализаторе.
///
/// Тесты, помеченные FIXME, фиксируют правила, которые анализатор может ещё
/// не доезжать; они станут зелёными вместе с доработкой LifeTimesAnalyzer.
/// </summary>
public sealed class LifetimeAnalyzerNegativeTests : IDisposable
{
	private readonly CompilerRunner _compiler = new();

	[Fact]
	public void UseAfterFunctionMove_FailsWithLT001()
	{
		// Правило 5: переменная деинициализирована после передачи владения в функцию.
		TestAssertions.AssertCompilationFails(
			_compiler, "LifetimeAnalyzerNegative", "LT001_UseAfterFunctionMove.cev", new ExpectedDiagnostic("LT001", 26));
	}

	[Fact]
	public void UseAfterRefMove_FailsWithLT001()
	{
		// Правило 5: после переноса владения в другую ссылку источник использовать нельзя.
		TestAssertions.AssertCompilationFails(
			_compiler, "LifetimeAnalyzerNegative", "LT001_UseAfterRefMove.cev", new ExpectedDiagnostic("LT001", 21));
	}

	[Fact]
	public void DeinitInIfThenUseAfterIf_FailsWithLT001()
	{
		// Правило 6: деинициализация в любой ветке => переменная деинициализирована после if/else.
		TestAssertions.AssertCompilationFails(
			_compiler, "LifetimeAnalyzerNegative", "LT001_DeinitInIfThenUse.cev", new ExpectedDiagnostic("LT001", 29));
	}

	[Fact]
	public void InnerBlockIntoOuterOwner_FailsWithLT002()
	{
		// Правило 4: нельзя присваивать в более долгоживущую ссылку объект из внутреннего блока.
		TestAssertions.AssertCompilationFails(
			_compiler, "LifetimeAnalyzerNegative", "LT002_InnerToOuter.cev", new ExpectedDiagnostic("LT002", 23));
	}

	[Fact]
	public void ShorterLivedIntoField_FailsWithLT002()
	{
		// Правило 4: объект внутреннего блока нельзя класть в поле (лайфтайм поля = лайфтайм объекта).
		TestAssertions.AssertCompilationFails(
			_compiler, "LifetimeAnalyzerNegative", "LT002_ShorterIntoField.cev", new ExpectedDiagnostic("LT002", 36));
	}

	[Fact]
	public void BorrowArgIntoClassField_FailsWithLT002()
	{
		// Правило 8: ref-параметр (и this) живут «бесконечно долго», назначать их в поле нельзя.
		// FIXME: может быть зелёным не сразу — зависит от текущей зрелости LifeTimesAnalyzer.
		TestAssertions.AssertCompilationFails(
			_compiler, "LifetimeAnalyzerNegative", "LT002_BorrowArgIntoClassField.cev", new ExpectedDiagnostic("LT002", 26));
	}

	[Fact]
	public void BorrowIntoOwnerReference_FailsWithLT003()
	{
		// Правило 2: заимствованную (ref) ссылку нельзя присваивать во владеющую (refo).
		TestAssertions.AssertCompilationFails(
			_compiler, "LifetimeAnalyzerNegative", "LT003_BorrowIntoOwner.cev", new ExpectedDiagnostic("LT003", 18));
	}

	[Fact]
	public void ReturnBorrowRef_FailsWithLT005()
	{
		// Правило: функция возвращает только владеющие ссылки; возврат ref запрещён.
		TestAssertions.AssertCompilationFails(
			_compiler, "LifetimeAnalyzerNegative", "LT005_ReturnBorrowRef.cev", new ExpectedDiagnostic("LT005", 11));
	}

	[Fact]
	public void StripFieldOwnerWithoutExchange_FailsWithLT006()
	{
		// Правило: снять владеющую ссылку с поля можно только через '<-'.
		TestAssertions.AssertCompilationFails(
			_compiler, "LifetimeAnalyzerNegative", "LT006_StripFieldOwnerPlainAssign.cev", new ExpectedDiagnostic("LT006", 31));
	}

	[Fact]
	public void ReassignInitializedClassField_FailsWithLT008()
	{
		// Правило: нельзя переназначать уже инициализированную нелокальную ссылку.
		// FIXME: может быть зелёным не сразу — зависит от текущей зрелости LifeTimesAnalyzer.
		TestAssertions.AssertCompilationFails(
			_compiler, "LifetimeAnalyzerNegative", "LT008_ReassignInitializedClassField.cev", new ExpectedDiagnostic("LT008", 34));
	}

	[Fact]
	public void AliasedRefPassedAsOwner_FailsWithLT010()
	{
		// Правило 7: владеющую ссылку с локальным алиасом нельзя передавать как владение.
		TestAssertions.AssertCompilationFails(
			_compiler, "LifetimeAnalyzerNegative", "LT010_AliasedRefPassedAsOwner.cev", new ExpectedDiagnostic("LT010", 26));
	}

	[Fact]
	public void AliasedFieldRefPassedAsOwner_FailsWithLT010()
	{
		// Правило 7: владеющую ссылку с алиасом в ref-поле класса нельзя передавать как владение.
		TestAssertions.AssertCompilationFails(
			_compiler, "LifetimeAnalyzerNegative", "LT010_AliasedFieldRefPassedAsOwner.cev", new ExpectedDiagnostic("LT010", 38));
	}

	[Fact]
	public void UseAfterExchangeAcrossBranches_FailsWithLT001()
	{
		// Правило 6: деинициализация ('<-') в if-ветке распространяется на всё условие.
		TestAssertions.AssertCompilationFails(
			_compiler, "LifetimeAnalyzerNegative", "LT001_UseAfterExchangeAcrossBranches.cev", new ExpectedDiagnostic("LT001", 61));
	}

	[Fact]
	public void DoubleMoveAfterBranchMerge_FailsWithLT001()
	{
		// Правило 6: переназначение в else-ветке не «оживляет» переменную,
		// деинициализированную в if-ветке (двойной перенос владения запрещён).
		TestAssertions.AssertCompilationFails(
			_compiler, "LifetimeAnalyzerNegative", "LT001_DoubleMoveAfterBranchMerge.cev", new ExpectedDiagnostic("LT001", 51));
	}

	[Fact]
	public void OwnerIntoRefbParamField_FailsWithLT002()
	{
		// Правило 8: ref-параметр живёт «бесконечно долго», как и его поля;
		// локальный владелец живёт короче и не может туда попасть.
		TestAssertions.AssertCompilationFails(
			_compiler, "LifetimeAnalyzerNegative", "LT002_OwnerIntoRefbParamField.cev", new ExpectedDiagnostic("LT002", 29));
	}

	[Fact]
	public void InnerOwnerIntoBorrowField_FailsWithLT002()
	{
		// Правило 4: лайфтайм поля = лайфтайм объекта; объект внутреннего блока
		// не может попасть в ref-поле объекта из внешнего блока.
		TestAssertions.AssertCompilationFails(
			_compiler, "LifetimeAnalyzerNegative", "LT002_InnerOwnerIntoBorrowField.cev", new ExpectedDiagnostic("LT002", 36));
	}

	[Fact]
	public void RefbParamIntoOwnerParam_FailsWithLT003()
	{
		// Правило 2: заимствованную (ref) ссылку нельзя передавать во владеющий (refo) параметр.
		TestAssertions.AssertCompilationFails(
			_compiler, "LifetimeAnalyzerNegative", "LT003_RefbParamIntoOwnerParam.cev", new ExpectedDiagnostic("LT003", 21));
	}

	[Fact]
	public void OwnerFieldIntoOwnerParam_FailsWithLT006()
	{
		// Правило: владеющую (refo) ссылку с поля класса можно снять только через '<-',
		// но не передачей поля во владеющий параметр.
		TestAssertions.AssertCompilationFails(
			_compiler, "LifetimeAnalyzerNegative", "LT006_OwnerFieldIntoOwnerParam.cev", new ExpectedDiagnostic("LT006", 42));
	}

	[Fact]
	public void ExchangeStripShorterReceiver_FailsWithLT007()
	{
		// Правило: получатель, рождённый во внутреннем блоке, живёт короче объекта,
		// с поля которого снимается ссылка через '<-' => LT007.
		TestAssertions.AssertCompilationFails(
			_compiler, "LifetimeAnalyzerNegative", "LT007_ExchangeStripShorterReceiver.cev", new ExpectedDiagnostic("LT007", 47));
	}

	[Fact]
	public void AnonymousNewIntoBorrow_FailsWithLT009()
	{
		// Правило: анонимный 'new' можно присваивать только во владеющую (refo) ссылку.
		TestAssertions.AssertCompilationFails(
			_compiler, "LifetimeAnalyzerNegative", "LT009_AnonymousNewIntoBorrow.cev", new ExpectedDiagnostic("LT009", 33));
	}

	[Fact]
	public void MoveAfterRefbFieldAlias_FailsWithLT010()
	{
		// Правило 7: владеющую ссылку с алиасом (задаваемым через ref-поле класса)
		// нельзя передавать как владение.
		TestAssertions.AssertCompilationFails(
			_compiler, "LifetimeAnalyzerNegative", "LT010_MoveAfterRefbFieldAlias.cev", new ExpectedDiagnostic("LT010", 41));
	}

	[Fact]
	public void LifetimesThisArgShorterThanReceiver_FailsWithLT002()
	{
		// Связь 'b >= this': receiver живёт во внешнем блоке, значение — во внутреннем.
		// Значение живёт короче объекта, в чьё поле оно попадёт => LT002 на стороне вызова.
		TestAssertions.AssertCompilationFails(
			_compiler, "LifetimeAnalyzerNegative", "LT002_LifetimesThisArgShorterThanReceiver.cev", new ExpectedDiagnostic("LT002", 38));
	}

	[Fact]
	public void LifetimesReturnArgShorterThanReceiver_FailsWithLT002()
	{
		// Связь 'source >= return': получатель результата живёт дольше источника
		// из внутреннего блока => LT002 на стороне вызова.
		TestAssertions.AssertCompilationFails(
			_compiler, "LifetimeAnalyzerNegative", "LT002_LifetimesReturnArgShorterThanReceiver.cev", new ExpectedDiagnostic("LT002", 29));
	}

	[Fact]
	public void LifetimesReturnOwnerArgShorterThanReceiver_FailsWithLT002()
	{
		// Та же проверка '>= return', но для owner-refo (refo) аргумента:
		// результат нельзя сохранять в более долгоживущую ссылку => LT002.
		TestAssertions.AssertCompilationFails(
			_compiler, "LifetimeAnalyzerNegative", "LT002_LifetimesReturnOwnerArgShorterThanReceiver.cev", new ExpectedDiagnostic("LT002", 30));
	}

	[Fact]
	public void CtorEmptyLifetimesOwnerArgInField_FailsWithLT002()
	{
		// Пустая секция lifetimes () отключает автогенерацию 'data >= this' для
		// конструктора: без связи owner-аргумент нельзя положить в поле this (LT002).
		TestAssertions.AssertCompilationFails(
			_compiler, "LifetimeAnalyzerNegative", "LT002_CtorEmptyLifetimesOwnerArgInField.cev", new ExpectedDiagnostic("LT002", 22));
	}

	[Fact]
	public void CtorThisArgShorterThanReceiver_FailsWithLT002()
	{
		// Связь 'data >= this' в конструкторе: this принадлежит переменной внешнего
		// блока, значение создаётся во внутреннем и живёт короче => LT002.
		TestAssertions.AssertCompilationFails(
			_compiler, "LifetimeAnalyzerNegative", "LT002_CtorThisArgShorterThanReceiver.cev", new ExpectedDiagnostic("LT002", 31));
	}

	[Fact]
	public void ReturnFieldBorrowWithoutReturnThis_FailsWithLT005()
	{
		// Правило 7.6: возврат ref-поля (лайфтайм this) без связи 'return >= this'
		// дал бы результат, переживающий объект => LT005.
		TestAssertions.AssertCompilationFails(
			_compiler, "LifetimeAnalyzerNegative", "LT005_ReturnFieldBorrowWithoutReturnThis.cev", new ExpectedDiagnostic("LT005", 17));
	}

	[Fact]
	public void PassLinkedOwnerAfterExchange_FailsWithLT011()
	{
		// Обмен '<-' через поле связывает владельца с получателем через LinkVars;
		// передавать такой владелец как владение в область с другим временем жизни
		// нельзя (CheckLinkedVarsLifetimesError) => LT011.
		TestAssertions.AssertCompilationFails(
			_compiler, "LifetimeAnalyzerNegative", "LT011_PassLinkedOwnerAfterExchange.cev", new ExpectedDiagnostic("LT011", 41));
	}

	[Fact]
	public void ReturnLinkedObjAfterExchange_FailsWithLT012()
	{
		// Возвращаемый владелец связан через LinkVars с получателем '<-' => LT012.
		TestAssertions.AssertCompilationFails(
			_compiler, "LifetimeAnalyzerNegative", "LT012_ReturnLinkedObjAfterExchange.cev", new ExpectedDiagnostic("LT012", 35));
	}

	[Fact]
	public void ReturnObjWithUnlinkedBorrowFieldAlias_FailsWithLT013()
	{
		// ref-аргумент, записанный в ref-поле возвращаемого объекта, остаётся
		// алиасом obj (цепочка SetAliase поднимается по Parent); лайфтайм параметра
		// короче return => возвращать obj нельзя (LT013).
		TestAssertions.AssertCompilationFails(
			_compiler, "LifetimeAnalyzerNegative", "LT013_ReturnObjWithUnlinkedBorrowFieldAlias.cev", new ExpectedDiagnostic("LT013", 36));
	}

	[Fact]
	public void WorkerSetNewInnerWrapper_BorrowArg_FailsWithLT002()
	{
		// ref-параметр метода (без lifetimes-связки с this) имеет «неизвестный»/внешний лайфтайм и
		// не может быть сохранён в ref-поле объекта: время жизни аргумента может оказаться короче this.
		TestAssertions.AssertCompilationFails(_compiler, "LifetimeAnalyzerNegative",
			"LT002_WorkerSetNewInnerWrapper_BorrowArg.cev", new ExpectedDiagnostic("LT002", 33));
	}

	[Fact]
	public void WorkerSetNewInnerWrapperRefo_MissingThisLink_FailsWithLT016()
	{
		// Для own/refo-аргумента задана связка content >= this, но владение не передано в this:
		// аргумент не сохранён в поле/не связан с объектом, поэтому требование передачи лайфтайма не выполнено.
		TestAssertions.AssertCompilationFails(_compiler, "LifetimeAnalyzerNegative",
			"LT016_WorkerSetNewInnerWrapperRefo_MissingThisLink.cev", new ExpectedDiagnostic("LT016", 31));
	}

	[Fact]
	public void WorkerSetNewInnerWrapper_OwnWrapperField_FailsWithLT002()
	{
		// ref-параметр метода без lifetimes не связан с this; сохранение его owner-поля (OwnWrapper)
		// в ref-поле объекта недопустимо: источник может жить меньше получателя.
		TestAssertions.AssertCompilationFails(_compiler, "LifetimeAnalyzerNegative",
			"LT002_WorkerSetNewInnerWrapper_OwnWrapperField.cev", new ExpectedDiagnostic("LT002", 48));
	}

	[Fact]
	public void WorkerSetNewInnerWrapperByBorrow_BorrowField_FailsWithLT002()
	{
		// ref-параметр метода без lifetimes не связан с this; сохранение его ref-поля (BorrowWrapper)
		// в ref-поле объекта недопустимо: источник может жить меньше получателя.
		TestAssertions.AssertCompilationFails(_compiler, "LifetimeAnalyzerNegative",
			"LT002_WorkerSetNewInnerWrapperByBorrow_BorrowField.cev", new ExpectedDiagnostic("LT002", 48));
	}

	[Fact]
	public void ReturnLocalRef_And_MissingOwnershipTransfer_FailsWithLT002_LT016()
	{
		// Две независимые ошибки в одном файле: возврат ссылки на локальное значение (LT002)
		// и невыполненное требование передачи владения own-аргумента с lifetime-связкой (LT016).
		TestAssertions.AssertCompilationFails(_compiler, "LifetimeAnalyzerNegative",
			"LT002_LT016_ReturnLocalAndMissingOwnershipTransfer.cev",
			new ExpectedDiagnostic("LT002", 36),
			new ExpectedDiagnostic("LT002", 41),
			new ExpectedDiagnostic("LT016", 39));
	}

	[Fact]
	public void AssignBorrowParamToForeignWrapperField_FailsWithLT002()
	{
		// ref-параметр метода без lifetime-связки с this не может быть сохранён в ref-поле чужого объекта.
		TestAssertions.AssertCompilationFails(_compiler, "LifetimeAnalyzerNegative",
			"LT002_AssignBorrowParamToForeignObjectField.cev", new ExpectedDiagnostic("LT002", 75));
	}

	[Fact]
	public void ReturnBorrowedDoubleWrapperParam_FailsWithLT005()
	{
		// Возврат заимствованного ref-параметра как ref-результата запрещён (ForReturn).
		TestAssertions.AssertCompilationFails(_compiler, "LifetimeAnalyzerNegative",
			"LT005_ReturnBorrowParamAsRef.cev", 
			new ExpectedDiagnostic("LT005", 75), 
			new ExpectedDiagnostic("LT005", 80));
	}

	[Fact]
	public void ReturnDoubleWrapperCapturingFieldBorrow_FailsWithLT002()
	{
		// Конструктор DoubleIntWrapper требует borrow-аргумент с lifetime >= this; borrow от поля (loc xer)
		// не удовлетворяет требованию времени жизни для возвращаемого объекта.
		TestAssertions.AssertCompilationFails(_compiler, "LifetimeAnalyzerNegative",
			"LT002_ReturnDoubleWrapperCapturingFieldBorrow.cev", new ExpectedDiagnostic("LT002", 75));
	}

	[Fact]
	public void ReturnDoubleWrapperCapturingBorrowParam_FailsWithLT002()
	{
		// Borrow-параметр метода не может быть передан как аргумент с требуемым lifetime >= this
		// для конструируемого/возвращаемого объекта.
		TestAssertions.AssertCompilationFails(_compiler, "LifetimeAnalyzerNegative",
			"LT002_ReturnDoubleWrapperCapturingBorrowParam.cev", 
			new ExpectedDiagnostic("LT002", 75),
			new ExpectedDiagnostic("LT002", 80),
			new ExpectedDiagnostic("LT002", 101));
	}

	[Fact]
	public void PackedIntWrapper_CreatePackedInt_ReturnsMovedOwner_FailsWithLT016_LT010()
	{
		// lifetime-связка intRef >= this не выполнена (владение ушло в return), плюс повторный возврат
		// уже перемещённого owner-аргумента даёт ошибку алиасинга владения.
		TestAssertions.AssertCompilationFails(_compiler, "LifetimeAnalyzerNegative",
			"LT016_LT010_PackedIntWrapper_CreatePackedInt_ReturnsMovedOwner.cev",
			new ExpectedDiagnostic("LT010", 24),
			new ExpectedDiagnostic("LT016", 21));
	}

	[Fact]
	public void PackedIntWrapper_CreatePackedInt1_StoreBorrowThenReturnOwner_FailsWithLT002()
	{
		// Borrow/ref-путь от owner-аргумента нельзя сохранить в ref-поле объекта при неподходящей lifetime-связке.
		TestAssertions.AssertCompilationFails(_compiler, "LifetimeAnalyzerNegative",
			"LT002_PackedIntWrapper_CreatePackedInt1_StoreBorrowThenReturnOwner.cev",
			new ExpectedDiagnostic("LT002", 23));
	}

	[Fact]
	public void PackedIntWrapper_CreatePackedInt2_StoreBorrowThenReturnOwner_FailsWithLT002()
	{
		// Связка this >= return не даёт права хранить borrow от аргумента в ref-поле объекта.
		TestAssertions.AssertCompilationFails(_compiler, "LifetimeAnalyzerNegative",
			"LT002_PackedIntWrapper_CreatePackedInt2_StoreBorrowThenReturnOwner.cev",
			new ExpectedDiagnostic("LT002", 23));
	}

	[Fact]
	public void CreateLinkByCallMethodIncreasing_MoveAliasedBuilder_FailsWithLT010()
	{
		// builder уже связан с результатом Build(); повторное перемещение builder в новую owner-ссылку запрещено.
		TestAssertions.AssertCompilationFails(_compiler, "LifetimeAnalyzerNegative",
			"LT010_CreateLinkByCallMethodIncreasing_MoveAliasedBuilder.cev",
			new ExpectedDiagnostic("LT010", 94));
	}

	[Fact]
	public void CreateLinkByCallMethodDecreasing_BuildAliasAndSink_FailsWithLT002_LT010_LT002()
	{
		// Возврат/присваивание результата Build() с borrow из внешнего scope, затем move алиаснутого sink,
		// затем присваивание ref из более короткоживущего scope в более длинный.
		TestAssertions.AssertCompilationFails(_compiler, "LifetimeAnalyzerNegative",
			"LT002_LT010_CreateLinkByCallMethodDecreasing_BuildAliasAndSink.cev",
			new ExpectedDiagnostic("LT002", 115),
			new ExpectedDiagnostic("LT010", 122),
			new ExpectedDiagnostic("LT002", 127));
	}

	public void Dispose()
	{
		_compiler.Dispose();
		GC.SuppressFinalize(this);
	}
}