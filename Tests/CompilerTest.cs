using Tests.Infrastructure;
using Xunit;

namespace Tests;

/// <summary>
/// Интеграционные тесты компилятора CEvol.
/// Каждый тест компилирует .cev исходники через реальный компилятор (Compiler.Execute)
/// в изолированную временную папку, запускает полученный исполняемый файл в этой папке
/// (чтобы относительные файловые пути разрешались корректно) и проверяет поведение:
/// вывод в stdout, коды возврата и запись в файлы.
/// </summary>
/// <remarks>
/// Для корректного запуска тестов на машине должны быть установлены:
/// .NET SDK 10, а также clang в PATH (используется линковщиком компилятора).
/// Тесты рассчитаны на Windows-окружение разработки (в проекте используются
/// libLLVM.runtime.win-x64 и флаг линковки -llegacy_stdio_definitions).
/// </remarks>
public sealed class CompilerTest : IDisposable
{
	private readonly CompilerRunner _compiler = new();

	[Fact]
	public void Program_CompilesRunsWritesFile_AndPrintsExpectedOutput()
	{
		string exePath = _compiler.Compile("Compiler", ["Program.cev", "File.cev", "String.cev"]);

		// Программа читает строку со стандартного ввода (scanf), выводит её в консоль
		// и пишет её в файл popa.txt (относительный путь -> нужна рабочая папка).
		const string inputLine = "Hello CEvol Test";

		var result = ExecutableRunner.Run(
			exePath,
			workingDirectory: _compiler.WorkDir,
			standardInput: inputLine + "\n");

		Assert.False(result.TimedOut, "Программа превысила таймаут.");
		Assert.Equal(0, result.ExitCode);

		Assert.Contains("aboba111", result.CombinedOutput);
		Assert.Contains("LALALALALALA", result.CombinedOutput);

		// structure.Num = 10 + 15 = 25, выводится через printf("%d\n", ...)
		Assert.Contains("25", result.CombinedOutput);

		// bigArray[1][3] = 7, выводится через printf("%d", ...)
		Assert.Contains("7", result.CombinedOutput);

		// Прочитанная со входа строка выводится обратно в консоль.
		Assert.Contains(inputLine, result.CombinedOutput);

		// И та же строка записывается в файл popa.txt (File.Write + strlen).
		string outputFilePath = Path.Combine(_compiler.WorkDir, "popa.txt");
		Assert.True(File.Exists(outputFilePath), $"Файл {outputFilePath} не был создан.");
		Assert.Equal(inputLine, File.ReadAllText(outputFilePath));
	}

	[Fact]
	public void Test2_CompilesRuns_AndWritesExpectedFile()
	{
		string exePath = _compiler.Compile("Compiler", ["test2.cev", "String.cev", "File.cev"]);

		var result = ExecutableRunner.Run(exePath, workingDirectory: _compiler.WorkDir);

		Assert.False(result.TimedOut, "Программа превысила таймаут.");
		Assert.Equal(0, result.ExitCode);

		// File.Write(refo globalStrTets, 4) записывает первые 4 байта строки "aboba" -> "abob".
		string outputFilePath = Path.Combine(_compiler.WorkDir, "popa.txt");
		Assert.True(File.Exists(outputFilePath), $"Файл {outputFilePath} не был создан.");
		Assert.Equal("abob", File.ReadAllText(outputFilePath));

		// connTest.ConnType = 500, затем SetConnectType(10) -> 510, выводится PrintConnectType().
		Assert.Contains("510", result.CombinedOutput);
	}

	[Fact]
	public void Arithmetic_IntegerOperations_ReturnZero_Runs()
	{
		string exePath = _compiler.Compile("Compiler", ["Arithmetic.cev"]);

		var result = ExecutableRunner.Run(exePath, workingDirectory: _compiler.WorkDir);

		Assert.False(result.TimedOut, "Программа превысила таймаут.");
		Assert.Equal(0, result.ExitCode);
	}

	[Fact]
	public void ReturnValue_TreatedAsProcessExitCode()
	{
		string exePath = _compiler.Compile("Compiler", ["ReturnValue.cev"]);

		var result = ExecutableRunner.Run(exePath, workingDirectory: _compiler.WorkDir);

		Assert.False(result.TimedOut, "Программа превысила таймаут.");
		// main возвращает 5 - 3 = 2; это значение становится кодом возврата процесса.
		Assert.Equal(2, result.ExitCode);
	}

	[Fact]
	public void CompileError_ThrowsAndDoesNotProduceExecutable()
	{
		// Broken.cev ссылается на неопределённую переменную -> ошибка компиляции,
		// исполняемый файл не должен создаваться.
		var ex = Assert.Throws<CompilationFailedException>(() => _compiler.Compile("Compiler", ["Broken.cev"]));

		Assert.False(File.Exists(ex.OutputPath), "При ошибке компиляции не должен создаваться exe.");
	}

	[Fact]
	public void BaseMemoryTests_CompilesRunsAndPrintsExpectedOutput()
	{
		string exePath = _compiler.Compile("Compiler", ["BaseMemoryTests.cev"]);

		var result = ExecutableRunner.Run(exePath, workingDirectory: _compiler.WorkDir);

		Assert.False(result.TimedOut, "Программа превысила таймаут.");
		Assert.Equal(0, result.ExitCode);

		// Проверяем точную последовательность строк вывода (по ссылкам serviceConnet/Count).
		string expectedOutput =
			"27\n" +
			"412\n" +
			"412\n" +
			"412\n" +
			"412\n" +
			"423\n" +
			"423\n" +
			"2341\n";

		// Нормализуем переводы строк: на Windows printf/C-рантайм и AppendLine в
		// ExecutableRunner добавляют CRLF, из-за чего система отдаёт "27\r\n\r\n...".
		var actualLines = result.StandardOutput
			.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries)
			.ToArray();
		var expectedLines = expectedOutput
			.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries)
			.ToArray();

		Assert.Equal(expectedLines, actualLines);
	}

	[Theory]
	[InlineData(0, "1\n10\n6\n8\n9\n10\n11\n12\n20")]
	[InlineData(1, "2\n11\n7\n9\n10\n11\n12\n13\n22")]
	[InlineData(7, "8\n17\n13\n15\n16\n17\n18\n19\n34")]
	[InlineData(20, "21\n30\n26\n28\n29\n30\n31\n32\n60")]
	public void BaseArraysTest_PrintsExpectedOutput(int input, string expectedOutput)
	{
		string exePath = _compiler.Compile("Compiler", ["BaseArraysTest.cev"]);

		// Программа читает одно целое число со стандартного ввода (scanf "%d"),
		// заполняет двумерный массив arr[i][j] = num + i + j и выводит выбранные ячейки.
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

	[Theory]
	[InlineData(10, "value0: 10\nvalue1: 11\nvalue2: 12\nCHANGE SECOND\nvalue0: 10\nvalue1: 20\nvalue2: 12\n[dtor] IntValueWrapper(10)\n[dtor] IntValueWrapper(20)\n[dtor] IntValueWrapper(12)")]
	[InlineData(1, "value0: 1\nvalue1: 2\nvalue2: 3\nCHANGE SECOND\nvalue0: 1\nvalue1: 2\nvalue2: 3\n[dtor] IntValueWrapper(1)\n[dtor] IntValueWrapper(2)\n[dtor] IntValueWrapper(3)")]
	[InlineData(15, "value0: 15\nvalue1: 16\nvalue2: 17\nCHANGE SECOND\nvalue0: 15\nvalue1: 30\nvalue2: 17\n[dtor] IntValueWrapper(15)\n[dtor] IntValueWrapper(30)\n[dtor] IntValueWrapper(17)")]
	public void RefArrayOfObjectsTest_PrintsExpectedOutput(int input, string expectedOutput)
	{
		string exePath = _compiler.Compile("Compiler", ["RefArrayOfObjectsTest.cev"]);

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


	public void Dispose()
	{
		_compiler.Dispose();
		GC.SuppressFinalize(this);
	}
}
