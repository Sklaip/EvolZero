using Antlr4.Runtime;
using Antlr4.Runtime.Tree;
using EvolZero.Core;
using EvolZero.Core.Analysis;
using EvolZero.Core.Analysis.Semantic;
using EvolZero.Core.LogicModels.Statements;
using EvolZero.Core.MemebersModels;
using EvolZero.Core.Services;
using EvolZero.Core.Services.Members;
using EvolZero.Generation;
using EvolZero.Parsing;
using LLVMSharp.Interop;
using System.Reflection.Emit;
using System.Runtime.InteropServices;
using System.Text;

namespace EvolZero
{
    internal class Compiler
    {
        private LLVMTargetMachineRef _targetMachine;

        private class FileUnit
        {
            public string FilePath { get; set; } = string.Empty;
            public string Content { get; set; } = string.Empty;
            public IParseTree Tree { get; set; } = null!;
            public MembersTableBuilder TableBuilder { get; set; } = null!;
            public string Namespace { get; set; } = null!;
        }

        public void Execute(List<string> inputFiles, string outputFile)
        {
            LLVM.InitializeNativeTarget();
            LLVM.InitializeNativeAsmPrinter();
            LLVM.InitializeNativeAsmParser();

            LLVM.InitializeAllTargetInfos();
            LLVM.InitializeAllTargets();
            LLVM.InitializeAllTargetMCs();
            LLVM.InitializeAllAsmPrinters();

            var sourcesMap = new Dictionary<string, string>();
            var units = new List<FileUnit>();

            foreach (var filePath in inputFiles)
            {
                var fileContent = File.ReadAllText(filePath);
                sourcesMap[filePath] = fileContent;

                ICharStream stream = CharStreams.fromString(fileContent);
                var lexer = new CEvolLexer(stream);
                ITokenStream tokenStream = new CommonTokenStream(lexer);
                var parser = new CEvolParser(tokenStream);

                IParseTree tree = parser.program();

                units.Add(new FileUnit
                {
                    FilePath = filePath,
                    Content = fileContent,
                    Tree = tree
                });
            }

            string moduleName = Path.GetFileNameWithoutExtension(outputFile);
            if (string.IsNullOrWhiteSpace(moduleName))
            {
                moduleName = "main_module";
            }

            var codeGenerator = BuildCodeGenerator(moduleName);
			var typesProvider = new PlatformTypesProvider(codeGenerator);

			var baseTypesRefs = new Dictionary<TypeDesc, ITypeRef>();
			var baseFunctions = new Dictionary<IFunctionalBlockDesc, IFuncRefData>();

			var globalMembersTable = BuildBaseMembersTable(codeGenerator, baseTypesRefs, baseFunctions);
            var globalTypesList = new Dictionary<string, TypeDesc>(globalMembersTable.Types);


            var errorsBag = new ErrorsBag(sourcesMap);

            foreach (var unit in units)
            {
                var visitor = new MembersVisitor(errorsBag, unit.FilePath);
                visitor.Visit(unit.Tree);

                var membersTableBuilder = new MembersTableBuilder(visitor.CurrentNameSpace, visitor.Usings, 
					visitor.Classes, visitor.SingleFunctions, typesProvider, errorsBag);

                membersTableBuilder.PrepareTable(globalTypesList);
                unit.TableBuilder = membersTableBuilder;
                unit.Namespace = visitor.CurrentNameSpace;
            }

            foreach (var unit in units)
            {
                var currentTable = unit.TableBuilder.Build();
                globalMembersTable.Merge(currentTable);
            }

            globalMembersTable.ComputeSimpleTypes();

            var finder = new MembersFinder(globalMembersTable);
            foreach (var unit in units)
            {
                if (!string.IsNullOrEmpty(unit.Namespace))
                {
                    finder.AddNamespace(unit.Namespace);
                }
            }

            var program = new ProgramStatement(default);


            var cycles = globalMembersTable.CheckCyclicalDependence();
            if (cycles.Count > 0)
            {
                foreach (var item in cycles)
                {
                    // TODO: сюда передавать позицию в исходниках и сделать нормалььный текст ошибки, код
                    errorsBag.AddError("BasicSemanticsValidator", "code", 
                        $"Класс {item.Type.Name} содержит сам себя в поле {item.FiledName}", new PositionInSources("", 0, 0, 0));
                }
            }

			var signsGen = new SignaturesGenerator(codeGenerator);
			var refsManager = new MembersRefsManager(typesProvider, signsGen, globalMembersTable, baseTypesRefs, baseFunctions);
			SetCompileTimeFunctions(globalMembersTable, typesProvider, refsManager);

			foreach (var unit in units)
            {
                var logicVisitor = new LogicVisitor(finder, refsManager, errorsBag, unit.FilePath);
                logicVisitor.Visit(unit.Tree);
                var statement = logicVisitor.ResultStatement;

                program.AddStatement(statement);
            }

            if (errorsBag.HasErrors)
            {
                Console.WriteLine(errorsBag.BuildErrorsMessage());
                return;
            }

            var referencesAnalazer = new LifeTimesAnalyzer(errorsBag, new LiftimesConsumer(finder, refsManager));
            referencesAnalazer.Visit(program);

            var accessAnalazer = new AccessAnalyzer(errorsBag);
            accessAnalazer.Visit(program);

            if (!errorsBag.HasErrors)
            {
				refsManager.BuildSigantures(codeGenerator);
				var emitter = new Emitter(codeGenerator, refsManager);
                emitter.Build(program);

                Compile(emitter.CodeGenerator, outputFile);
            }
            else
            {
                Console.WriteLine(errorsBag.BuildErrorsMessage());
            }
        }

        private MembersTable BuildBaseMembersTable(CodeGenerator codeGenerator, Dictionary<TypeDesc, ITypeRef> baseTypesRefs,
			Dictionary<IFunctionalBlockDesc, IFuncRefData> baseFunctions)
        {
            var types = new Dictionary<string, TypeDesc>();
            types["void"] = new TypeDesc("void");
			baseTypesRefs[types["void"]] = codeGenerator.GetType(BaseTypes.Void);
			types["bool"] = new TypeDesc("bool");
			baseTypesRefs[types["bool"]] = codeGenerator.GetType(BaseTypes.Bool);
			types["byte"] = new IntegerTypeDesc("byte");
			baseTypesRefs[types["byte"]] = codeGenerator.GetType(BaseTypes.Byte);
			types["short"] = new IntegerTypeDesc("short");
			baseTypesRefs[types["short"]] = codeGenerator.GetType(BaseTypes.Short);
			types["int"] = new IntegerTypeDesc("int");
			baseTypesRefs[types["int"]] = codeGenerator.GetType(BaseTypes.Int);
			types["long"] = new IntegerTypeDesc("long");
			baseTypesRefs[types["long"]] = codeGenerator.GetType(BaseTypes.Long);
			types["sbyte"] = new IntegerTypeDesc("sbyte");
			baseTypesRefs[types["sbyte"]] = codeGenerator.GetType(BaseTypes.SByte);
			types["ushort"] = new IntegerTypeDesc("ushort");
			baseTypesRefs[types["ushort"]] = codeGenerator.GetType(BaseTypes.UShort);
			types["uint"] = new IntegerTypeDesc("uint");
			baseTypesRefs[types["uint"]] = codeGenerator.GetType(BaseTypes.UInt);
			types["ulong"] = new IntegerTypeDesc("ulong");
			baseTypesRefs[types["ulong"]] = codeGenerator.GetType(BaseTypes.ULong);
			types["float"] = new FloatTypeDesc("float");
			baseTypesRefs[types["float"]] = codeGenerator.GetType(BaseTypes.Float);
			types["double"] = new FloatTypeDesc("double");
			baseTypesRefs[types["double"]] = codeGenerator.GetType(BaseTypes.Double);

			// Неявные расширения без потери точности/диапазона (строже C# для int/long->float/double где теряется точность).
			types["byte"].CanExpandedTo.AddRange(types["short"], types["ushort"], types["int"], types["uint"], types["long"], types["ulong"], types["float"], types["double"]);
			types["sbyte"].CanExpandedTo.AddRange(types["short"], types["int"], types["long"], types["float"], types["double"]);
			types["short"].CanExpandedTo.AddRange(types["int"], types["long"], types["float"], types["double"]);
			types["ushort"].CanExpandedTo.AddRange(types["int"], types["uint"], types["long"], types["ulong"], types["float"], types["double"]);
			types["int"].CanExpandedTo.AddRange(types["long"], types["double"]);
			types["uint"].CanExpandedTo.AddRange(types["long"], types["ulong"], types["double"]);
			types["float"].CanExpandedTo.Add(types["double"]);

			types[AnonymousObjectTypeDesc.TYPE_NAME] = new AnonymousObjectTypeDesc();

			var functions = new Dictionary<string, FuncDesc[]>();

			// TODO: это по сути платформозависимая логика, malloc и free может и не быть. Потом куда-;нибудь вынести
			var ponterToByte = new TypeSpec(types["byte"], [Qualifier.Owner, Qualifier.Reference]);
			var sizeType = new TypeSpec(types["ulong"]);
			var voidType = new TypeSpec(types["void"]);

			var mallocFunc = new FuncDesc(ponterToByte, "malloc", [new Argument(sizeType, "size")], false, AccessModifier.Public, [], true);
			functions["malloc"] = [mallocFunc];
			var freeFunc = new FuncDesc(voidType, "free", [new Argument(ponterToByte, "ptr")], false, AccessModifier.Public, [], true);
			functions["free"] = [freeFunc];

			baseFunctions[mallocFunc] = codeGenerator. DeclareMalloc().Refs;
			baseFunctions[freeFunc] = codeGenerator.DeclareFree().Refs;


			return new MembersTable(functions, types);
        }

		private void SetCompileTimeFunctions(MembersTable table, PlatformTypesProvider typesProvider, MembersRefsManager refsManager)
		{
			var sizeType = new TypeSpec(table.Types["ulong"]);

			var sizeofFunc = new SizeofFunction(typesProvider, refsManager, sizeType);
			table.Functions["sizeof"] = [new FuncDesc(sizeType, "sizeof", [], false, AccessModifier.Public, [], false, sizeofFunc)];
		}

		private unsafe CodeGenerator BuildCodeGenerator(string moduleName)
        {
            string triple = LLVMTargetRef.DefaultTriple;
            var target = LLVMTargetRef.GetTargetFromTriple(triple);
            _targetMachine = target.CreateTargetMachine(
                triple,
                cpu: "generic",
                features: "",
                LLVMCodeGenOptLevel.LLVMCodeGenLevelDefault,
                LLVMRelocMode.LLVMRelocDefault,
                LLVMCodeModel.LLVMCodeModelDefault
            );

            LLVMTargetDataRef dataLayoutRef = _targetMachine.CreateTargetDataLayout();
            string dataLayoutString = new string(LLVM.CopyStringRepOfTargetData(dataLayoutRef));

            var context = LLVMContextRef.Create();
            var module = context.CreateModuleWithName(moduleName);

            module.Target = triple;
            module.DataLayout = dataLayoutString;

            var generator = new CodeGenerator(context, module);

			return generator;

		}

        private void Compile(CodeGenerator codeGenerator, string targetExePath)
        {
            var module = codeGenerator.GetModule();

            Console.WriteLine("================ ИСХОДНЫЙ IR ================");
            module.Dump();

            codeGenerator.VerifyModule();

            Console.WriteLine("\n================ ОПТИМИЗИРОВАННЫЙ IR ================");
            Optimize(module);

            string objFileName = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "output.obj" : "output.o";

            if (_targetMachine.TryEmitToFile(module, objFileName, LLVMCodeGenFileType.LLVMObjectFile, out string errorMessage))
            {
                Console.WriteLine($"Объектный файл успешно создан: {objFileName}");
            }
            else
            {
                Console.WriteLine($"Ошибка генерации: {errorMessage}");
                return;
            }

            LinkExecutable(objFileName, targetExePath);
        }

        private unsafe void Optimize(LLVMModuleRef module)
        {
            var triple = LLVMTargetRef.DefaultTriple;
            var target = LLVMTargetRef.GetTargetFromTriple(triple);

            var targetMachine = target.CreateTargetMachine(
                triple,
                "generic",
                "",
                LLVMCodeGenOptLevel.LLVMCodeGenLevelDefault,
                LLVMRelocMode.LLVMRelocDefault,
                LLVMCodeModel.LLVMCodeModelDefault
            );

            LLVMOpaquePassBuilderOptions* passOptions = LLVM.CreatePassBuilderOptions();
            byte[] passesBytes = Encoding.UTF8.GetBytes("default<O2>\0");

            LLVMOpaqueError* error = null;

            fixed (byte* pPasses = passesBytes)
            {
                error = LLVM.RunPasses(
                    (LLVMOpaqueModule*)module.Handle,
                    (sbyte*)pPasses,
                    (LLVMOpaqueTargetMachine*)targetMachine.Handle,
                    passOptions
                );
            }

            if (error != null)
            {
                sbyte* errMsg = LLVM.GetErrorMessage(error);
                string message = Marshal.PtrToStringUTF8((IntPtr)errMsg);
                Console.WriteLine($"Ошибка оптимизации: {message}");
                LLVM.DisposeErrorMessage(errMsg);
            }
            else
            {
                string optimizedIR = module.PrintToString();
                Console.WriteLine(optimizedIR);
            }

            LLVM.DisposePassBuilderOptions(passOptions);
        }


        private void LinkExecutable(string objFile, string exeFile)
        {
            using var process = new System.Diagnostics.Process();

            process.StartInfo.FileName = @"D:\Programs\LLVM\bin\clang.exe";
            process.StartInfo.Arguments = $"{objFile} -o {exeFile} -llegacy_stdio_definitions -lws2_32";

            process.StartInfo.UseShellExecute = false;
            process.StartInfo.RedirectStandardError = true;

            try
            {
                process.Start();
                process.WaitForExit();
                if (process.ExitCode != 0)
                {
                    string errors = process.StandardError.ReadToEnd();
                    Console.WriteLine($"Ошибка линковщика:\n{errors}");
                }
                else
                {
                    Console.WriteLine($"Исполняемый файл {exeFile} успешно собран!");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Ошибка запуска линковщика: {ex.Message}");
            }
        }
    }
}