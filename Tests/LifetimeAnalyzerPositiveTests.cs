using Tests.Infrastructure;

namespace Tests;

/// <summary>
/// Позитивные тесты анализа времён жизни (правила refo/ref).
/// Каждый позитивный тест не только собирает программу, но и запускает её:
/// исполняемый файл должен завершиться кодом 0 и вывести ровно ожидаемые строки.
/// Благодаря этому ошибка компилятора, из-за которой объект удаляется не в тот
/// момент (раньше/позже нужного), проявится как падение программы либо
/// неверный результат (мусор в памяти, перезапись живого объекта следующей аллокацией).
/// </summary>
public sealed class LifetimeAnalyzerPositiveTests : IDisposable
{
	private readonly CompilerRunner _compiler = new();

	[Fact]
	public void RefIntoBorrow_AliveAfterBorrowUse_PrintsCorrectValues()
	{
		// Правила 3, 5: владеющая refo отдаётся как ref через loc (промоушен refo -> ref
		// в компиляторе не реализован) без деинициализации; loc возвращает ref
		// с временем жизни объекта.
		string exePath = _compiler.Compile("LifetimeAnalyzerPositive", ["LT_Positive_RefIntoBorrow.cev"]);

		TestAssertions.AssertOutputLines(exePath, _compiler.WorkDir, new[]
		{
			"10", // печать через ref-аргумент после передачи по loc
			"10", // объект жив после передачи как borrow-аргумент
			"10", // loc на поле владеющей ссылки
		});
	}

	[Fact]
	public void OwnershipTransferNoReuse_PrintsValueInsideFunction()
	{
		// Правило 5: владение передано функции, исходная переменная больше не используется.
		string exePath = _compiler.Compile("LifetimeAnalyzerPositive", ["LT_Positive_OwnershipTransferNoReuse.cev"]);

		TestAssertions.AssertOutputLines(exePath, _compiler.WorkDir, new[] { "7" });
	}

	[Fact]
	public void FieldSameLifetime_ObjectSurvivesMoveIntoUninitializedField()
	{
		// Правило 4: лайфтайм поля равен лайфтайму объекта. Поле инициализируется в
		// конструкторе (внешнее присваивание полю трактуется как переназначение — LT008);
		// объект переживает перенос владения и доступен через поле.
		string exePath = _compiler.Compile("LifetimeAnalyzerPositive", ["LT_Positive_FieldSameLifetime.cev"]);

		TestAssertions.AssertOutputLines(exePath, _compiler.WorkDir, new[] { "5" });
	}

	[Fact]
	public void LifetimeScopes_BorrowOutlivesOwnerBlock_ProgramProducesCorrectOutput()
	{
		// Правило 1: владеющая refo удаляется при выходе из блока, ref — нет.
		// ref на долгоживущую переменную переживает блок (x == 11 после блока);
		// освобождённый в блоке объект не должен затирать последующие аллокации
		// (heap-reuse проверяет, что tmp удалён вовремя).
		string exePath = _compiler.Compile("LifetimeAnalyzerPositive", ["LT_Positive_LifetimeScopes.cev"]);

		TestAssertions.AssertOutputLines(exePath, _compiler.WorkDir, new[]
		{
			"11",
			"100",
			"200",
		});
	}

	[Fact]
	public void StripFieldViaExchange_OldObjectMovesToReceiver_PrintsBoth()
	{
		// Снятие владеющей ссылки с поля только через '<-': старый объект переезжает
		// в r, поле получает новый. Ни один объект не должен быть удалён раньше времени.
		string exePath = _compiler.Compile("LifetimeAnalyzerPositive", ["LT_Positive_StripFieldViaExchange.cev"]);

		TestAssertions.AssertOutputLines(exePath, _compiler.WorkDir, new[]
		{
			"1", // r.V = старое значение поля (объект o1 переехал в r, не удалён)
			"2", // holder.F.V = o2
		});
	}

	[Theory]
	// Ввод 1: обмен obj.Data <- structureOne только в if-ветке:
	// старый strcRec (57) удалён при переназначении через обмен; obj удалён в конце if-ветки
	// (деинициализация в else-if); obj.Data = structureOne освобождается вместе с obj;
	// strcRec = старый obj.Data (2).
	[InlineData(1,
		"num is 1\n" +
		"Structure destructor. Num: 57\n" +
		"Test function\n" +
		"TestObj destructor. ObjectNum: 2\n" +
		"  Data.Num: 21\n" +
		"  BorrowData.Num: 10\n" +
		"Structure destructor. Num: 21\n" +
		"End function\n" +
		"TestObj destructor. ObjectNum: 1\n" +
		"  Data.Num: 300\n" +
		"  BorrowData.Num: 10\n" +
		"Structure destructor. Num: 300\n" +
		"Structure destructor. Num: 2\n" +
		"Structure destructor. Num: 10")]
	// Ввод 2: PassOwnerRef забирает владение obj в else-if-ветке (объект удалён внутри неё);
	// structureOne деинициализирован в if-ветке, поэтому его деструктор вставлен в else-if-ветку.
	[InlineData(2,
		"num is 2\n" +
		"ownering sum: 23\n" +
		"TestObj destructor. ObjectNum: 2\n" +
		"  Data.Num: 2\n" +
		"  BorrowData.Num: 21\n" +
		"Structure destructor. Num: 2\n" +
		"Test function\n" +
		"Structure destructor. Num: 21\n" +
		"End function\n" +
		"TestObj destructor. ObjectNum: 1\n" +
		"  Data.Num: 300\n" +
		"  BorrowData.Num: 10\n" +
		"Structure destructor. Num: 300\n" +
		"Structure destructor. Num: 57\n" +
		"Structure destructor. Num: 10")]
	// Ввод 3: PassBorrowRef не забирает владение; в else-ветку вставлены деструкторы structureOne и obj.
	[InlineData(3,
		"num is 3\n" +
		"borrow sum: 59\n" +
		"Test function\n" +
		"Structure destructor. Num: 21\n" +
		"TestObj destructor. ObjectNum: 2\n" +
		"  Data.Num: 2\n" +
		"  BorrowData.Num: 57\n" +
		"Structure destructor. Num: 2\n" +
		"End function\n" +
		"TestObj destructor. ObjectNum: 1\n" +
		"  Data.Num: 300\n" +
		"  BorrowData.Num: 10\n" +
		"Structure destructor. Num: 300\n" +
		"Structure destructor. Num: 57\n" +
		"Structure destructor. Num: 10")]
	public void IfElseDestructionOrder_OwnershipAndBorrowAcrossBranches(int input, string expectedOutput)
	{
		// Правило 6 + механика LiftimesConsumer: деинициализация в любой ветке if/else-if/else
		// приводит к вставке деинициализации в остальные ветки. Тест проверяет точный порядок
		// вызова деструкторов по каждой ветке.
		// Пустые строки (printf("\n") в начале/в конце dtor) NormalizeLines отбрасывает.
		string exePath = _compiler.Compile("LifetimeAnalyzerPositive", ["LT_Positive_IfElseDestructionOrder.cev"]);

		var result = ExecutableRunner.Run(
			exePath,
			workingDirectory: _compiler.WorkDir,
			standardInput: input + "\n");

		Assert.False(result.TimedOut, "Программа превысила таймаут.");
		Assert.Equal(0, result.ExitCode);

		var expectedLines = TestAssertions.NormalizeLines(expectedOutput);
		var actualLines = TestAssertions.NormalizeLines(result.StandardOutput);
		Assert.Equal(expectedLines, actualLines);
	}

	[Fact]
	public void LifetimesOwnerArgInCtor_AutoAndExplicitThisLink_PrintsValues()
	{
		// Автогенерация 'data >= this' для конструктора без секции lifetimes (правило для
		// ctor) и явная связь 'data >= this': владелец/заимствование из внешнего блока
		// может лечь в поле this; алиас-поле пишет обратно в исходный объект.
		string exePath = _compiler.Compile("LifetimeAnalyzerPositive", ["LT_Positive_LifetimesOwnerArgInCtor.cev"]);

		TestAssertions.AssertOutputLines(exePath, _compiler.WorkDir, new[]
		{
			"11", // holder.Data.Num после автогенерированной связи
			"22", // bh.Num() после явной связи data >= this
			"33", // запись через алиас-поле BorrowData видна источнику
		});
	}

	[Fact]
	public void LifetimesBorrowArgThisInField_BorrowArgWithThisLink_PrintsValues()
	{
		// Связь 'b >= this' приравнивает лайфтайм ref-параметра к this, иначе
		// ref-аргумент жил бы «бесконечно долго» и поле его принять не могло (LT002).
		// Поле — алиас источника, деструктор источника срабатывает в конце main.
		string exePath = _compiler.Compile("LifetimeAnalyzerPositive", ["LT_Positive_LifetimesBorrowArgThisInField.cev"]);

		TestAssertions.AssertOutputLines(exePath, _compiler.WorkDir, new[]
		{
			"7", // box.Num() после вызова Put с 'b >= this'
			"8", // запись через алиас-поле Data видна источнику
			"Structure dtor: 8", // владелец source удалён первым (обратный порядок локальных)
			"Structure dtor: 1", // base-значение удалено после box, чтобы ref-поле box.Data оставалось валидным
		});
	}

	[Fact]
	public void LifetimesReturnThisField_ReturnThisLink_PrintsValues()
	{
		// Связь 'return >= this' приравнивает лайфтайм возвращаемого значения к this:
		// ref-поле можно вернуть (правило 7.6), результат — алиас поля.
		string exePath = _compiler.Compile("LifetimeAnalyzerPositive", ["LT_Positive_LifetimesReturnThisField.cev"]);

		TestAssertions.AssertOutputLines(exePath, _compiler.WorkDir, new[]
		{
			"10", // чтение Value через GetRef до записи
			"42", // запись через возвращённый ref видна полю Value
		});
	}

	[Fact]
	public void LifetimesReturnArgSameScope_ReturnLink_PrintsValues()
	{
		// Связь 'source >= return' (правило 7.5) разрешает возвращать заимствованную
		// ссылку: лайфтайм источника приравнен к лайфтайму возвращаемого значения.
		string exePath = _compiler.Compile("LifetimeAnalyzerPositive", ["LT_Positive_LifetimesReturnArgSameScope.cev"]);

		TestAssertions.AssertOutputLines(exePath, _compiler.WorkDir, new[]
		{
			"5", // result.Num — алиас structureOne
			"6", // запись через result видна structureOne
		});
	}

	[Fact]
	public void LifetimesReturnArgWithBorrowFieldAlias_ReturnLink_PrintsValues()
	{
		// 'structureOne >= return' приравнивает лайфтайм ref-аргумента к return:
		// аргумент можно положить в ref-поле возвращаемого объекта (алиас-цепочка
		// поля не короче лайфтайма возвращаемого значения, LT013 не срабатывает).
		string exePath = _compiler.Compile("LifetimeAnalyzerPositive", ["LT_Positive_LifetimesReturnArgWithBorrowFieldAlias.cev"]);

		TestAssertions.AssertOutputLines(exePath, _compiler.WorkDir, new[]
		{
			"311", // obj.Sum() = Data.Num (300) + BorrowData.Num (11)
			"12", // запись через алиас BorrowData видна исходному объекту
		});
	}

	[Fact]
	public void LifetimesMultiLinks_MixedThisAndReturnLinks_PrintsValues()
	{
		// Несколько связей в одной секции: 'b >= this' класть в поле, 'a >= return'
		// возвращать как ref — оба аргумента проходят свои проверки независимо.
		string exePath = _compiler.Compile("LifetimeAnalyzerPositive", ["LT_Positive_LifetimesMultiLinks.cev"]);

		TestAssertions.AssertOutputLines(exePath, _compiler.WorkDir, new[]
		{
			"1", // box.Pinned.Num — алиас one ('b >= this')
			"2", // returned.Num — алиас two ('a >= return')
		});
	}

	[Theory]
	[InlineData(-1,
		"EXIT Count: 5\n" +
		"Counter destructor. Id: 1\n" +
		"Counter destructor. Count: 5\n" +
		"CounterCore destructor. Id: 1\n" +
		"CounterCore destructor. Seed: 4")]
	[InlineData(3,
		"Count: 5\n" +
		"Count: 15\n" +
		"Count: 37\n" +
		"EXIT Count: 37\n" +
		"Counter destructor. Id: 1\n" +
		"Counter destructor. Count: 37\n" +
		"CounterCore destructor. Id: 1\n" +
		"CounterCore destructor. Seed: 11")]
	[InlineData(7,
		"Count: 5\n" +
		"Count: 19\n" +
		"Count: 49\n" +
		"Count: 97\n" +
		"Counter destructor. Id: 1\n" +
		"Counter destructor. Count: 97\n" +
		"Count: 73\n" +
		"Counter destructor. Id: 4\n" +
		"Counter destructor. Count: 73\n" +
		"Count: 95\n" +
		"Counter destructor. Id: 5\n" +
		"Counter destructor. Count: 95\n" +
		"Counter destructor. Id: 120\n" +
		"Counter destructor. Count: 5\n" +
		"tempCounter Seed: 0\n" +
		"CounterCore destructor. Id: 120\n" +
		"CounterCore destructor. Seed: 0\n" +
		"Count: 131\n" +
		"EXIT Count: 131\n" +
		"Counter destructor. Id: 6\n" +
		"Counter destructor. Count: 131\n" +
		"CounterCore destructor. Id: 1\n" +
		"CounterCore destructor. Seed: 21")]
	[InlineData(10,
		"Count: 5\n" +
		"Count: 22\n" +
		"Count: 58\n" +
		"Count: 115\n" +
		"Counter destructor. Id: 1\n" +
		"Counter destructor. Count: 115\n" +
		"Count: 85\n" +
		"Counter destructor. Id: 4\n" +
		"Counter destructor. Count: 85\n" +
		"Count: 110\n" +
		"Counter destructor. Id: 5\n" +
		"Counter destructor. Count: 110\n" +
		"Counter destructor. Id: 120\n" +
		"Counter destructor. Count: 5\n" +
		"tempCounter Seed: 0\n" +
		"CounterCore destructor. Id: 120\n" +
		"CounterCore destructor. Seed: 0\n" +
		"Count: 149\n" +
		"Counter destructor. Id: 6\n" +
		"Counter destructor. Count: 149\n" +
		"Counter destructor. Id: 140\n" +
		"Counter destructor. Count: 5\n" +
		"tempCounter Seed: 0\n" +
		"CounterCore destructor. Id: 140\n" +
		"CounterCore destructor. Seed: 0\n" +
		"Count: 194\n" +
		"Counter destructor. Id: 7\n" +
		"Counter destructor. Count: 194\n" +
		"Counter destructor. Id: 160\n" +
		"Counter destructor. Count: 5\n" +
		"tempCounter Seed: 0\n" +
		"CounterCore destructor. Id: 160\n" +
		"CounterCore destructor. Seed: 0\n" +
		"Count: 245\n" +
		"Counter destructor. Id: 8\n" +
		"Counter destructor. Count: 245\n" +
		"Counter destructor. Id: 180\n" +
		"Counter destructor. Count: 5\n" +
		"tempCounter Seed: 0\n" +
		"CounterCore destructor. Id: 180\n" +
		"CounterCore destructor. Seed: 0\n" +
		"Count: 302\n" +
		"EXIT Count: 302\n" +
		"Counter destructor. Id: 9\n" +
		"Counter destructor. Count: 302\n" +
		"CounterCore destructor. Id: 1\n" +
		"CounterCore destructor. Seed: 33")]
	public void LT_Positive_IfInWhileDestructionOrder(int input, string expectedOutput)
	{
		string exePath = _compiler.Compile("LifetimeAnalyzerPositive", ["LT_Positive_IfInWhileDestructionOrder.cev"]);

		var result = ExecutableRunner.Run(
			exePath,
			workingDirectory: _compiler.WorkDir,
			standardInput: input + "\n");

		Assert.False(result.TimedOut, "Программа превысила таймаут.");
		Assert.Equal(0, result.ExitCode);

		var actualLines = result.StandardOutput
			.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries)
			.ToArray();
		var expectedLines = expectedOutput
			.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries)
			.ToArray();

		Assert.Equal(expectedLines, actualLines);
	}

	[Fact]
	public void ComplexLifetimeScenarios_Test1_TransitiveLifetimes()
	{
		string exePath = _compiler.Compile("LifetimeAnalyzerPositive", ["LT_Positive_ComplexLifetimeScenarios.cev"]);
		var result = ExecutableRunner.Run(exePath, workingDirectory: _compiler.WorkDir, standardInput: "1\n");
		Assert.False(result.TimedOut, "Программа превысила таймаут.");
		Assert.Equal(0, result.ExitCode);
		Assert.Equal(new[]
		{
			"Values: 42, 42",
			"Updated through alias: 99",
			"[dtor] DoubleIntWrapper(99)",
			"[dtor] IntWrapper(BorrowInt=99, Id=42)",
		}, TestAssertions.NormalizeLines(result.StandardOutput));
	}

	[Theory]
	[InlineData(1, new[]
	{
		"intValue: 2",
		"intWapper: 2",
		"holder: 2",
		"doubleWrapper.BorrowWrapperValue: 1",
		"doubleWrapper.BorrowWrapper.BorrowInt: 2",
		"doubleWrapper.OwnWrapper.BorrowInt: 1",
		"change",
		"holder: 2",
		"doubleWrapper.BorrowWrapperValue: 4",
		"doubleWrapper.BorrowWrapper.BorrowInt: 2",
		"doubleWrapper.OwnWrapper.BorrowInt: 4",
		"[dtor] IntWrapperHolder(Index=5, Content=2)",
		"[dtor] IntWrapper(BorrowInt=2, Id=2)",
		"[dtor] DoubleIntWrapper(4)",
		"[dtor] IntWrapper(BorrowInt=4, Id=1)",
		"[dtor] IntWrapper(BorrowInt=2, Id=0)",
		"[dtor] IntValueWrapper(2)",
	})]
	[InlineData(4, new[]
	{
		"intValue: 8",
		"intWapper: 8",
		"holder: 8",
		"doubleWrapper.BorrowWrapperValue: 4",
		"doubleWrapper.BorrowWrapper.BorrowInt: 8",
		"doubleWrapper.OwnWrapper.BorrowInt: 4",
		"change",
		"holder: 8",
		"doubleWrapper.BorrowWrapperValue: 7",
		"doubleWrapper.BorrowWrapper.BorrowInt: 8",
		"doubleWrapper.OwnWrapper.BorrowInt: 7",
		"[dtor] IntWrapperHolder(Index=5, Content=8)",
		"[dtor] IntWrapper(BorrowInt=8, Id=2)",
		"[dtor] DoubleIntWrapper(7)",
		"[dtor] IntWrapper(BorrowInt=7, Id=1)",
		"[dtor] IntWrapper(BorrowInt=8, Id=0)",
		"[dtor] IntValueWrapper(8)",
	})]
	[InlineData(7, new[]
	{
		"intValue: 14",
		"intWapper: 14",
		"holder: 14",
		"doubleWrapper.BorrowWrapperValue: 7",
		"doubleWrapper.BorrowWrapper.BorrowInt: 14",
		"doubleWrapper.OwnWrapper.BorrowInt: 7",
		"change",
		"holder: 14",
		"doubleWrapper.BorrowWrapperValue: 10",
		"doubleWrapper.BorrowWrapper.BorrowInt: 14",
		"doubleWrapper.OwnWrapper.BorrowInt: 10",
		"[dtor] IntWrapperHolder(Index=5, Content=14)",
		"[dtor] IntWrapper(BorrowInt=14, Id=2)",
		"[dtor] DoubleIntWrapper(10)",
		"[dtor] IntWrapper(BorrowInt=10, Id=1)",
		"[dtor] IntWrapper(BorrowInt=14, Id=0)",
		"[dtor] IntValueWrapper(14)",
	})]
	public void ComplexLifetimeScenarios_Test2_ValuePassingWithoutVar(int inputNum, string[] expectedLines)
	{
		string exePath = _compiler.Compile("LifetimeAnalyzerPositive", ["LT_Positive_ComplexLifetimeScenarios.cev"]);
		var result = ExecutableRunner.Run(exePath, workingDirectory: _compiler.WorkDir, standardInput: $"2\n{inputNum}\n");
		Assert.False(result.TimedOut, "Программа превысила таймаут.");
		Assert.Equal(0, result.ExitCode);
		Assert.Equal(expectedLines, TestAssertions.NormalizeLines(result.StandardOutput));
	}

	[Fact]
	public void ComplexLifetimeScenarios_Test3_BuilderScopedLifetimes()
	{
		string exePath = _compiler.Compile("LifetimeAnalyzerPositive", ["LT_Positive_ComplexLifetimeScenarios.cev"]);
		var result = ExecutableRunner.Run(exePath, workingDirectory: _compiler.WorkDir, standardInput: "3\n");
		Assert.False(result.TimedOut, "Программа превысила таймаут.");
		Assert.Equal(0, result.ExitCode);
		Assert.Equal(new[]
		{
			"Built 1: 100",
			"[dtor] DoubleIntWrapper(100)",
			"[dtor] IntWrapper(BorrowInt=100, Id=100)",
			"Built 2: 200",
			"[dtor] DoubleIntWrapper(200)",
			"[dtor] IntWrapper(BorrowInt=200, Id=200)",
			"Built 3: 150",
			"[dtor] DoubleIntWrapper(150)",
			"[dtor] IntWrapper(BorrowInt=150, Id=150)",
			"[dtor] DoubleIntWrapperBuilder(150)",
		}, TestAssertions.NormalizeLines(result.StandardOutput));
	}

	[Fact]
	public void ComplexLifetimeScenarios_Test4_ExchangeAndJointTransfer()
	{
		string exePath = _compiler.Compile("LifetimeAnalyzerPositive", ["LT_Positive_ComplexLifetimeScenarios.cev"]);
		var result = ExecutableRunner.Run(exePath, workingDirectory: _compiler.WorkDir, standardInput: "4\n");
		Assert.False(result.TimedOut, "Программа превысила таймаут.");
		Assert.Equal(0, result.ExitCode);
		Assert.Equal(new[]
		{
			"After exchange: detached=10, current=55",
			"ConsumeLinkedPair: holder.Index=10, holder.Content=55, detached=10",
			"[dtor] IntWrapper(BorrowInt=10, Id=10)",
			"[dtor] IntWrapperHolder(Index=10, Content=55)",
			"[dtor] IntWrapper(BorrowInt=55, Id=55)",
		}, TestAssertions.NormalizeLines(result.StandardOutput));
	}

	[Fact]
	public void ComplexLifetimeScenarios_Test5_ExchangeOverwriteAndDestructors()
	{
		string exePath = _compiler.Compile("LifetimeAnalyzerPositive", ["LT_Positive_ComplexLifetimeScenarios.cev"]);
		var result = ExecutableRunner.Run(exePath, workingDirectory: _compiler.WorkDir, standardInput: "5\n");
		Assert.False(result.TimedOut, "Программа превысила таймаут.");
		Assert.Equal(0, result.ExitCode);
		Assert.Equal(new[]
		{
			"[dtor] IntWrapper(BorrowInt=1, Id=1)",
			"After 1st exchange, sink1=100",
			"After 2nd exchange, sink2=1, holder.Content=2",
			"[dtor] IntWrapper(BorrowInt=1, Id=1)",
			"[dtor] IntWrapper(BorrowInt=100, Id=100)",
			"[dtor] IntWrapperHolder(Index=100, Content=2)",
			"[dtor] IntWrapper(BorrowInt=2, Id=2)",
		}, TestAssertions.NormalizeLines(result.StandardOutput));
	}

	[Fact]
	public void ComplexLifetimeScenarios_Test6_HolderAndWorkerWorkflow()
	{
		string exePath = _compiler.Compile("LifetimeAnalyzerPositive", ["LT_Positive_ComplexLifetimeScenarios.cev"]);
		var result = ExecutableRunner.Run(exePath, workingDirectory: _compiler.WorkDir, standardInput: "6\n");
		Assert.False(result.TimedOut, "Программа превысила таймаут.");
		Assert.Equal(0, result.ExitCode);
		Assert.Equal(new[]
		{
			"Worker inner via GetInnerWrapper: 7",
			"Exchanged via Worker.TookIntWrapperToReturn: 11",
			"[dtor] IntWrapper(BorrowInt=11, Id=11)",
			"[dtor] IntWrapperHolder(Index=7, Content=22)",
			"[dtor] IntWrapper(BorrowInt=22, Id=22)",
			"[dtor] Worker(Inner=7)",
			"[dtor] IntWrapper(BorrowInt=7, Id=7)",
		}, TestAssertions.NormalizeLines(result.StandardOutput));
	}

	[Fact]
	public void ComplexLifetimeScenarios_Test7_BranchingOwnershipAndExchange()
	{
		string exePath = _compiler.Compile("LifetimeAnalyzerPositive", ["LT_Positive_ComplexLifetimeScenarios.cev"]);
		var result = ExecutableRunner.Run(exePath, workingDirectory: _compiler.WorkDir, standardInput: "7\n");
		Assert.False(result.TimedOut, "Программа превысила таймаут.");
		Assert.Equal(0, result.ExitCode);
		Assert.Equal(new[]
		{
			"ConsumeIntWrapper: 200",
			"[dtor] IntWrapper(BorrowInt=200, Id=200)",
			"Branch 1 done",
			"After if-else: holder.Content=100, w2=300",
			"[dtor] IntWrapper(BorrowInt=300, Id=300)",
			"[dtor] IntWrapperHolder(Index=5, Content=100)",
			"[dtor] IntWrapper(BorrowInt=100, Id=100)",

			"[dtor] IntWrapper(BorrowInt=300, Id=300)",
			"Branch 2 swapped, w2=100",
			"After if-else: holder.Content=200, w2=100",
			"[dtor] IntWrapper(BorrowInt=100, Id=100)",
			"[dtor] IntWrapperHolder(Index=5, Content=200)",
			"[dtor] IntWrapper(BorrowInt=200, Id=200)",

			"ReadWrapper: 200",
			"[dtor] IntWrapper(BorrowInt=200, Id=200)",
			"After if-else: holder.Content=100, w2=300",
			"[dtor] IntWrapper(BorrowInt=300, Id=300)",
			"[dtor] IntWrapperHolder(Index=5, Content=100)",
			"[dtor] IntWrapper(BorrowInt=100, Id=100)",
		}, TestAssertions.NormalizeLines(result.StandardOutput));
	}

	// --- Порядок вызова неявных деструкторов для массивов не-simple типов ---
	// Элемент массива (Holder) не является простым типом и не объявляет dtor явно:
	// его неявный деструктор разрушает поле refo Leaf, который печатает "[dtor] Leaf(id)".
	// Порядок строк проверяет, что деструкторы элементов вызваны ровно по одному разу
	// и в порядке возрастания индекса (для многомерного массива — по строкам).

	[Fact]
	public void ArrayDestructionOrder_RefToArray()
	{
		// Владеющая ссылка на кучный массив не-simple элементов (refo refo[3] Holder).
		string exePath = _compiler.Compile("LifetimeAnalyzerPositive", ["LT_Positive_ArrayDtorOrder_RefToArray.cev"]);

		TestAssertions.AssertOutputLines(exePath, _compiler.WorkDir, new[]
		{
			"created",
			"[dtor] Leaf(1)",
			"[dtor] Leaf(2)",
			"[dtor] Leaf(3)",
		});
	}

	[Fact]
	public void ArrayDestructionOrder_PlainArray()
	{
		// Встроенный массив владеющих ссылок без внешней ссылки на массив (refo[3] Holder).
		string exePath = _compiler.Compile("LifetimeAnalyzerPositive", ["LT_Positive_ArrayDtorOrder_PlainArray.cev"]);

		TestAssertions.AssertOutputLines(exePath, _compiler.WorkDir, new[]
		{
			"created",
			"[dtor] Leaf(1)",
			"[dtor] Leaf(2)",
			"[dtor] Leaf(3)",
		});
	}

	[Fact]
	public void ArrayDestructionOrder_MultidimensionalArray()
	{
		// Многомерный массив не-simple элементов (own refo[2][3] Holder).
		string exePath = _compiler.Compile("LifetimeAnalyzerPositive", ["LT_Positive_ArrayDtorOrder_MultidimensionalArray.cev"]);

		TestAssertions.AssertOutputLines(exePath, _compiler.WorkDir, new[]
		{
			"created",
			"[dtor] Leaf(1)",
			"[dtor] Leaf(2)",
			"[dtor] Leaf(3)",
			"[dtor] Leaf(4)",
			"[dtor] Leaf(5)",
			"[dtor] Leaf(6)",
		});
	}

	[Fact]
	public void ArrayDestructionOrder_ArrayOfRefsField()
	{
		// Массив ссылок как поле не-simple объекта: разрушается неявным деструктором Bag.
		string exePath = _compiler.Compile("LifetimeAnalyzerPositive", ["LT_Positive_ArrayDtorOrder_ArrayOfRefs.cev"]);

		TestAssertions.AssertOutputLines(exePath, _compiler.WorkDir, new[]
		{
			"created",
			"[dtor] Leaf(1)",
			"[dtor] Leaf(2)",
			"[dtor] Leaf(3)",
		});
	}

	[Fact]
	public void ArrayDestructionOrder_RefToArrayOfRefs()
	{
		// Заимствующая ссылка на массив ссылок (ref refo[3] Holder) не разрушает элементы:
		// деструкторы вызываются один раз владельцем массива.
		string exePath = _compiler.Compile("LifetimeAnalyzerPositive", ["LT_Positive_ArrayDtorOrder_RefToArrayOfRefs.cev"]);

		TestAssertions.AssertOutputLines(exePath, _compiler.WorkDir, new[]
		{
			"alias: 1",
			"[dtor] Leaf(1)",
			"[dtor] Leaf(2)",
			"[dtor] Leaf(3)",
		});
	}

	public void Dispose()
	{
		_compiler.Dispose();
		GC.SuppressFinalize(this);
	}
}