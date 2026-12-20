using System.Linq;
using EvolZero.Core;
using EvolZero.Core.MemebersModels;
using EvolZero.Core.Services;
using EvolZero.Generation;
using EvolZero.Parsing.Models;

namespace EvolZero.Parsing
{
	public class MembersTableBuilder
	{
		private string _currentNameSpace { get; }
		private HashSet<string> _usings { get; }
		private Dictionary<string, ClassSignature> _classes = new();
		private Dictionary<string, List<FuncSignature>> _singleFunctions = new();
		private Dictionary<string, TypeDesc> _parsedClasses = new();
		private Dictionary<string, FuncDesc[]> _parsedSingleFunctions = new Dictionary<string, FuncDesc[]>();

		private IReadOnlyDictionary<string, TypeDesc> _existsClasses = null!;
		private IPlatformTypesProvider _typesProvider;
		private readonly ErrorsBag? _errorsBag;

		public MembersTableBuilder(string currentNamespcae, HashSet<string> usings, Dictionary<string, ClassSignature> classes,
			Dictionary<string, List<FuncSignature>> singleFunctions, IPlatformTypesProvider typesProvider, ErrorsBag? errorsBag = null)
		{
			_currentNameSpace = currentNamespcae;
			_usings = usings;
			_classes = classes;
			_singleFunctions = singleFunctions;
			_typesProvider = typesProvider;
			_errorsBag = errorsBag;
		}

		private TypeDesc FindTypeForDeclaring(TypeDeclaring typeDecl, string? currentClassName)
		{
			var typeDesc = FindTypeDesc(typeDecl.TypeName);

			if (typeDesc == null && currentClassName != null)
			{
				typeDesc = FindTypeDesc($"{currentClassName}${typeDecl.TypeName}");
			}

			// этого типа не существует
			if (typeDesc == null)
				throw new NotImplementedException();

			return typeDesc;
		}

		private TypeDesc? FindTypeDesc(string name)
		{
			if (!_parsedClasses.TryGetValue(name, out TypeDesc? type)
				&& !_parsedClasses.TryGetValue($"{_currentNameSpace}.{name}", out type))
			{
				if (_existsClasses.TryGetValue($"{name}", out type)) return type;

				foreach (var use in _usings)
				{
					if (_existsClasses.TryGetValue($"{use}.{name}", out type)) return type;
				}

				// этого типа не существует
				return null;
			}

			return type;
		}


		private static bool SameSignature(Argument[] left, bool leftInfArgs, Argument[] right, bool rightInfArgs)
		{
			if (leftInfArgs != rightInfArgs) return false;
			if (left.Length != right.Length) return false;
			for (int i = 0; i < left.Length; i++)
			{
				if (!left[i].Declaring.Equals(right[i].Declaring)) return false;
			}
			return true;
		}

		private static string FormatSignature(string name, Argument[] args, bool infArgs)
		{
			var parts = args.Select(a => a.Declaring.ToString());
			var inf = infArgs ? "infargs " : "";
			return $"{name}({inf}{string.Join(", ", parts)})";
		}
		private void ConstructorsAnalyze(List<ConstructorSignature> constructorsList, TypeDesc currentClass)
		{
			foreach (var ctor in constructorsList)
			{
				var arguments = new List<Argument>();

				string funcName = $"{currentClass.Name}_ctor";

				if (ctor.Arguments != null)
				{
					foreach ((TypeDeclaring Type, string Name) funcArgument in ctor.Arguments)
					{
						TypeDesc argumentType = FindTypeForDeclaring(funcArgument.Type, currentClass.Name);
						var declaring = new TypeSpec(argumentType, QualifierWorkpiece.ToQualifiers(funcArgument.Type.Qualifiers));
						arguments.Add(new Argument(declaring, funcArgument.Name));
					}
				}

				IFuncRefData funcRefs;
				bool infArgs = ctor.modifiers.Contains("infargs"); // TODO: енумом модификаторы сделать что ли, или флагами
				bool isUnsafe = ctor.modifiers.Contains("unsafe");

				LifetimeDecl[] lifetimes;
				if (ctor.Lifetimes == null)
				{
					lifetimes = arguments.Where(x => x.Declaring.IsOwner).Select(x =>
						new LifetimeDecl(
							new LifetimeDecl.Key(LifetimeDecl.KeyType.Var, x.Name),
							new LifetimeDecl.Key(LifetimeDecl.KeyType.This, null)
						)).ToArray();
				}
				else
				{
					lifetimes = ctor.Lifetimes.ToArray();
				}

				var voidType = new TypeSpec(_existsClasses["void"]);
				var ctorDesc = new ConstructorDesc(arguments.ToArray(), ctor.Access, lifetimes, currentClass, voidType, isUnsafe);

				bool duplicate = currentClass.Constructors.Any(x => SameSignature(x.Arguments, x.IsInfArgs, ctorDesc.Arguments, ctorDesc.IsInfArgs));
				if (duplicate)
				{
					_errorsBag?.AddError("Semantic", "M002",
						$"Конструктор с такой сигнатурой уже объявлен в классе {currentClass.Name}: {FormatSignature(currentClass.Name, ctorDesc.Arguments, ctorDesc.IsInfArgs)}",
						ctor.Pos);
					continue;
				}

				currentClass.Constructors.Add(ctorDesc);
			}
		}

		private void DestructorsAnalyze(List<DestructorSignature> destructorsList, TypeDesc currentClass)
		{
			var voidType = new TypeSpec(_existsClasses["void"]);
			foreach (var dtor in destructorsList)
			{
				if (currentClass.Destructors.Count > 0)
				{
					_errorsBag?.AddError("Semantic", "M005",
						$"Деструктор уже объявлен в классе {currentClass.Name}",
						dtor.Pos);
					continue;
				}

				string funcName = $"{currentClass.Name}_dtor";
				bool isUnsafe = dtor.modifiers.Contains("unsafe");
				currentClass.Destructors.Add(new DestructorDesc(dtor.Access, currentClass, voidType, isUnsafe));
			}
		}

		private void MethodsAnalyze(Dictionary<string, List<FuncSignature>> rawFunctionsList,
			Dictionary<string, MethodDesc[]> listToAdd, TypeDesc currentClass)
		{
			foreach (var funcsKey in rawFunctionsList.Keys)
			{
				var funcList = new List<MethodDesc>();

				foreach (var func in rawFunctionsList[funcsKey])
				{
					TypeDesc returnType = FindTypeForDeclaring(func.ReturnType, currentClass.Name);
					var returnTypeQualifers = QualifierWorkpiece.ToQualifiers(func.ReturnType.Qualifiers);

					var arguments = new List<Argument>();

					string funcName = $"{currentClass.Name}_{func.Name}"; // TODO: если неколько функций с одним именем, то это в названии надо учитывать

					if (func.Arguments != null)
					{
						foreach ((TypeDeclaring Type, string Name) funcArgument in func.Arguments)
						{
							TypeDesc argumentType = FindTypeForDeclaring(funcArgument.Type, currentClass.Name);
							var declaring = new TypeSpec(argumentType, QualifierWorkpiece.ToQualifiers(funcArgument.Type.Qualifiers));
							arguments.Add(new Argument(declaring, funcArgument.Name));
						}
					}

					bool infArgs = func.modifiers.Contains("infargs"); // TODO: енумом модификаторы сделать что ли, или флагами
					bool isUnsafe = func.modifiers.Contains("unsafe");
					var resutlTypeSpec = new TypeSpec(returnType, returnTypeQualifers);

					var funcDesc = new MethodDesc(resutlTypeSpec, func.Name, arguments.ToArray(), infArgs, func.Access,
						func.Lifetimes?.ToArray() ?? [], currentClass, isUnsafe);
					funcList.Add(funcDesc);
				}

				var unique = new List<MethodDesc>();
				for (int i = 0; i < funcList.Count; i++)
				{
					var method = funcList[i];
					if (unique.Any(x => SameSignature(x.Arguments, x.IsInfArgs, method.Arguments, method.IsInfArgs)))
					{
						var src = rawFunctionsList[funcsKey][i];
						_errorsBag?.AddError("Semantic", "M003",
							$"Метод с такой сигнатурой уже объявлен в классе {currentClass.Name}: {FormatSignature(method.Name, method.Arguments, method.IsInfArgs)}",
							src.Pos);
						continue;
					}
					unique.Add(method);
				}

				listToAdd.Add(funcsKey, unique.ToArray());
			}
		}

		private void FunctionsAnalyze(Dictionary<string, List<FuncSignature>> rawFunctionsList,
			Dictionary<string, FuncDesc[]> listToAdd)
		{
			foreach (var funcsKey in rawFunctionsList.Keys)
			{
				var funcList = new List<FuncDesc>();

				foreach (var func in rawFunctionsList[funcsKey])
				{
					TypeDesc returnType = FindTypeForDeclaring(func.ReturnType, null);
					var returnTypeQualifers = QualifierWorkpiece.ToQualifiers(func.ReturnType.Qualifiers);

					var arguments = new List<Argument>();

					string funcName = func.Name;

					if (func.Arguments != null)
					{
						foreach ((TypeDeclaring Type, string Name) funcArgument in func.Arguments)
						{
							TypeDesc argumentType = FindTypeForDeclaring(funcArgument.Type, null);
							var declaring = new TypeSpec(argumentType, QualifierWorkpiece.ToQualifiers(funcArgument.Type.Qualifiers));
							arguments.Add(new Argument(declaring, funcArgument.Name));
						}
					}

					bool infArgs = func.modifiers.Contains("infargs"); // TODO: енумом модификаторы сделать что ли, или флагами
					bool isUnsafe = func.modifiers.Contains("unsafe");
					var resutlTypeSpec = new TypeSpec(returnType, returnTypeQualifers);

					var funcDesc = new FuncDesc(resutlTypeSpec, func.Name, arguments.ToArray(), infArgs, func.Access,
						func.Lifetimes?.ToArray() ?? [], isUnsafe);
					funcList.Add(funcDesc);
				}

				var unique = new List<FuncDesc>();
				for (int i = 0; i < funcList.Count; i++)
				{
					var func = funcList[i];
					if (unique.Any(x => SameSignature(x.Arguments, x.IsInfArgs, func.Arguments, func.IsInfArgs)))
					{
						var src = rawFunctionsList[funcsKey][i];
						_errorsBag?.AddError("Semantic", "M004",
							$"Функция с такой сигнатурой уже объявлена: {FormatSignature(func.Name, func.Arguments, func.IsInfArgs)}",
							src.Pos);
						continue;
					}
					unique.Add(func);
				}

				listToAdd.Add(funcsKey, unique.ToArray());
			}
		}

		public void PrepareTable(Dictionary<string, TypeDesc> generalTypesList)
		{
			_parsedClasses = new Dictionary<string, TypeDesc>();

			foreach (var currentClass in _classes.Values)
			{
				if (generalTypesList.ContainsKey(currentClass.Name))
				{
					//такой класс уже существует
					throw new NotImplementedException();
					//_errorsBag.AddError("Semantic", "M001", $"Класс {currentClass.Name} уже существует.", currentClass.po);
				}

				var generics = new List<GenericParamDesc>();
				var classDesc = new TypeDesc(currentClass.Name, [], [], [], [], generics);

				_parsedClasses.Add(currentClass.Name, classDesc);
				generalTypesList.Add(currentClass.Name, classDesc);

				for (int i = 0; i < currentClass.GenericParams.Count; i++)
				{
					string? param = currentClass.GenericParams[i];
					var genericParamName = $"{currentClass.Name}${param}";
					var genericParam = new GenericParamDesc(genericParamName, null!, [], [], [], [], param, i);

					generics.Add(genericParam);
					_parsedClasses.Add(genericParamName, genericParam);
					generalTypesList.Add(genericParamName, genericParam);
				}
			}

			_existsClasses = generalTypesList;
		}

		private void BuildClassesList()
		{
			foreach (var currentClass in _classes.Values)
			{
				var currentClassTypeDesc = _parsedClasses[currentClass.Name];

				uint fieldNum = 0;
				foreach (var field in currentClass.Fields.Values)
				{
					TypeDesc fieldType = FindTypeForDeclaring(field.Type, currentClass.Name);
					var qualifers = QualifierWorkpiece.ToQualifiers(field.Type.Qualifiers);

					//if (!fieldType.IsBaseType && (qualifers == null || qualifers.Length < 1)) throw new NotImplementedException(); // TODO: сделать возможность пихать класс в класс по значению
					var typeSpec = new TypeSpec(fieldType, qualifers);
					currentClassTypeDesc.Variables.Add(field.Name, new VariableDesc(typeSpec, field.Name, fieldNum, field.Access));

					fieldNum++;
				}

				if (currentClass.Ctors.Count == 0) currentClass.Ctors.Add(new ConstructorSignature(null, [], AccessModifier.Public, []));
				if (currentClass.Dtors.Count == 0) currentClass.Dtors.Add(new DestructorSignature([], AccessModifier.Public));

				MethodsAnalyze(currentClass.Functions, currentClassTypeDesc.Functions, currentClassTypeDesc);
				ConstructorsAnalyze(currentClass.Ctors, currentClassTypeDesc);
				DestructorsAnalyze(currentClass.Dtors, currentClassTypeDesc);
			}
		}

		public MembersTable Build()
		{
			BuildClassesList();
			FunctionsAnalyze(_singleFunctions, _parsedSingleFunctions);

			return new MembersTable(_parsedSingleFunctions, _parsedClasses);
		}
	}
}
