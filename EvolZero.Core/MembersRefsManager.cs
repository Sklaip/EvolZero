using EvolZero.Core.MemebersModels;
using EvolZero.Core.Services;

namespace EvolZero.Core
{
	public class MembersRefsManager
	{
		private readonly IPlatformTypesProvider _typesProvider;
		private readonly ISignaturesGenerator _signaturesGenerator;
		private static readonly TypeRefStub _typeStub = new();
		private static readonly FuncRefDataStub _funcStub = new();

		/// <summary>
		/// <see cref="ITypeRef"/> мы храним не на каждый TypeSpec, 
		/// а только на уникальную связку Type и списка generic параметров
		/// </summary>
		private Dictionary<TypeApplication, ITypeRef> _typesList;
		private Dictionary<GenericParamDesc, HashSet<TypeApplication>> _genericParamsImplementations = new();

		private Dictionary<IFunctionalBlockDesc, Dictionary<TypeApplication, (IFuncRefData refData, TypeSpec[] configuredArgs)>> _classMembersList = new();
		private Dictionary<IFunctionalBlockDesc, IFuncRefData> _singleFunctions;

		public MembersRefsManager(IPlatformTypesProvider typesProvider, ISignaturesGenerator signaturesGenerator, MembersTable table,
			Dictionary<TypeDesc, ITypeRef> baseTypes, IReadOnlyDictionary<IFunctionalBlockDesc, IFuncRefData> baseFunctions)
		{
			_typesProvider = typesProvider;
			_signaturesGenerator = signaturesGenerator;
			_typesList = baseTypes.Select(x => (new TypeApplication(x.Key), x.Value)).ToDictionary();
			_singleFunctions = new Dictionary<IFunctionalBlockDesc, IFuncRefData>(baseFunctions);

			foreach (var type in table.Types.Values)
			{
				if (type.HasGenericParams) continue;
				_typesList.TryAdd(new TypeApplication(type), _typeStub);

				AddClassMembers(type.Functions.Values.SelectMany(x => x), type);
				AddClassMembers(type.Constructors, type);
				AddClassMembers(type.Destructors, type);
			}

			AddFunctions(table.Functions.Values.SelectMany(x => x));
		}

		private void AddClassMembers(IEnumerable<IFunctionalBlockDesc> functions, TypeDesc parentType)
		{
			foreach (var func in functions)
			{
				if (!_classMembersList.TryGetValue(func, out var memberVariations))
				{
					memberVariations = new();
					_classMembersList[func] = memberVariations;
				}

				memberVariations[new TypeApplication(parentType)] = (_funcStub, []);
			}
		}

		private void AddFunctions(IEnumerable<IFunctionalBlockDesc> functions)
		{
			foreach (var func in functions)
			{
				if (_singleFunctions.TryGetValue(func, out var value) && value is not FuncRefDataStub) continue;
				_singleFunctions[func] = _funcStub;
			}
		}

		public void AddTypeIfGeneric(TypeSpec typeSpec)
		{
			if (typeSpec.ConfiguredGenericParams.Length > 0 || typeSpec.Type.HasGenericParams)
			{
				var application = GetApplication(typeSpec);
				_typesList.TryAdd(application, _typeStub);

				for (int i = 0; i < typeSpec.ConfiguredGenericParams.Length; i++)
				{
					TypeSpec genericParam = typeSpec.ConfiguredGenericParams[i];
					GenericParamDesc sourceGeneric = typeSpec.Type.GenericParams[i];

					if (!_genericParamsImplementations.TryGetValue(sourceGeneric, out HashSet<TypeApplication>? allGenericConfigurations))
					{
						allGenericConfigurations = new();
						_genericParamsImplementations[sourceGeneric] = allGenericConfigurations;
					}

					allGenericConfigurations.Add(GetApplication(genericParam));
				}
			}

		}

		public void AddFuncIfGeneric(IFunctionalBlockDesc func, TypeSpec parentTypeSpec)
		{
			//if(parentTypeSpec.Type.Name.Contains("DynamicArray") && parentTypeSpec.ConfiguredGenericParams.Length == 0)
			//{

			//}
			var parentType = GetApplication(parentTypeSpec);
			if (!parentType.Type.HasGenericParams) return;

			if (!_classMembersList.TryGetValue(func, out var memberVariations))
			{
				memberVariations = new();
				_classMembersList[func] = memberVariations;
			}

			var configuredArgs = new List<TypeSpec>();

			var sourceArgs = func.Arguments;
			for (int i = 0; i < sourceArgs.Length; i++)
			{
				var typeSpec = sourceArgs[i].Declaring;
				if (typeSpec.Type is not GenericParamDesc generic)
				{
					configuredArgs.Add(typeSpec);
				}
				else
				{
					TypeSpec currentConfiguedParameter = parentType.ConfiguredGenericParams[generic.ParamIndex];
					configuredArgs.Add(currentConfiguedParameter);
				}
			}

			memberVariations[parentType] = (_funcStub, configuredArgs.ToArray());
		}

		public TypeSpec FillGeneric(TypeSpec source, TypeSpec[] fillers)
		{
			if (source.Type is GenericParamDesc generic) // если это сам дженерик параметр, то просто заменяем его filler'ом
			{
				if (generic.ParamIndex >= fillers.Length)
				{
					//какая-то хуйня произошла, передан список филлеров не покрывающий текущий параметр
					throw new NotImplementedException();
				}

				return fillers[generic.ParamIndex];
			}
			else if (source.ConfiguredGenericParams.Length > 0) // если это тип у которого установлены дженерик параметры, то каждый из них тоже прогоняем через эту функцию на случай если у него самого есть незаполненные дженерик параметры
			{
				var filledGenerics = source.ConfiguredGenericParams.Select(x => FillGeneric(x, fillers)).ToArray();
				return new TypeSpec(source.Type, source.Qualifiers, filledGenerics);
			}
			else if (source.Type.HasGenericParams) // если это дженерик тип и дженерик парамтеры не заполнены то тупо заполняем их массивом fillers
			{
				if (fillers.Length != source.Type.GenericParams.Count)
					throw new NotImplementedException();

				return new TypeSpec(source.Type, source.Qualifiers, fillers);
			}

			// это не дженерик
			return source;
		}

		/// <summary>
		/// Возвращает <see cref="ITypeRef"/> без учета квалифиакторов, только Type + установленные Generic параметры
		/// </summary>
		/// <param name="typeSpec"></param>
		/// <returns></returns>
		public ITypeRef GetTypeRef(TypeSpec typeSpec)
		{
			return _typesList[GetApplication(typeSpec)];
		}

		public ITypeRef GetTypeRef(TypeSpec typeSpec, TypeSpec[]? genericFillers)
		{
			if (genericFillers != null)
			{
				typeSpec = FillGeneric(typeSpec, genericFillers);
			}

			return GetTypeRef(typeSpec);
		}

		/// <summary>
		/// Возвращает <see cref="ITypeRef"/> с учетом квалификаторов
		/// </summary>
		/// <param name="typeSpec"></param>
		/// <returns></returns>
		public ITypeRef GetRealTypeRef(TypeSpec typeSpec)
		{
			var baseType = GetTypeRef(typeSpec);
			if (!typeSpec.QualifiersExists) return baseType;

			if (typeSpec.Qualifiers.Length > 1)
				return typeSpec.Qualifiers[0].GetTypeRef(_typesProvider, typeSpec.Qualifiers.Skip(1), baseType);

			return typeSpec.Qualifiers[0].GetTypeRef(_typesProvider, [], baseType);
		}

		public ITypeRef GetRealTypeRef(TypeSpec typeSpec, TypeSpec[]? genericFillers)
		{
			if (genericFillers != null)
			{
				typeSpec = FillGeneric(typeSpec, genericFillers);
			}

			return GetRealTypeRef(typeSpec);
		}

		public IFuncRefData GetFunctionalBlockRef(IFunctionalBlockDesc desc, TypeSpec? parentType)
		{
			if (parentType != null)
			{
				var xer = _classMembersList[desc];
				return xer[GetApplication(parentType.Value)].refData;
			}
			else
			{
				return _singleFunctions[desc];
			}
		}

		/// <summary>
		/// Возвращает все <see cref="IFuncRefData"/> для переданной функции. Если эта обычная функция, то значение будет только одно, 
		/// в случае generic функций будут <see cref="IFuncRefData"/> на каждую конфигурацию generic параметров
		/// </summary>
		/// <param name="desc"></param>
		/// <returns></returns>
		public List<(TypeSpec? implictArg, IReadOnlyCollection<TypeSpec> args, IFuncRefData refData)> GetAllFunctionRefs(IFunctionalBlockDesc desc)
		{
			if (_classMembersList.TryGetValue(desc, out var refs))
			{
				return refs.Select(x =>
				{
					TypeSpec? implictArg = desc.ImplicitArgument != null ? FillGeneric(desc.ImplicitArgument.Value, x.Key.ConfiguredGenericParams) : null;
					return (implictArg, (IReadOnlyCollection<TypeSpec>)x.Value.configuredArgs, x.Value.refData);
				}
				).ToList();
			}
			else
			{
				return new List<(TypeSpec? implictArg, IReadOnlyCollection<TypeSpec> args, IFuncRefData refData)>()
				{
					(null, desc.Arguments.Select(x => x.Declaring).ToArray(), _singleFunctions[desc])
				};
			}
		}

		public void BuildSigantures(ICodeGenerator codeGenerator)
		{
			foreach (var (type, typeRef) in _typesList.ToArray())
			{
				if ((typeRef is not TypeRefStub) || type.Type is GenericParamDesc) continue;
				CreateTypeBody(codeGenerator, type);
			}

			foreach (var func in _singleFunctions.Keys.ToArray())
			{
				if (_singleFunctions.TryGetValue(func, out var value) && value is not FuncRefDataStub) continue;
				var funcRef = _signaturesGenerator.CreateFunctionSiganture(func, GetRealTypeRef, source => source);
				_singleFunctions[func] = funcRef;
			}

			foreach ((var blockDesc, var refs) in _classMembersList)
			{
				var sourceArgs = blockDesc.Arguments;

				// TODO: написать дженерик где T будет использоваться только для возвращаемого типа и посмотреть где отъебнет
				foreach (var configuredParentType in refs.Keys)
				{
					if (configuredParentType.ConfiguredGenericParams.Any(x => x.Type is GenericParamDesc))
					{
						var array = configuredParentType.ConfiguredGenericParams
							.Where(x => x.Type is GenericParamDesc)
							.Select(x => (GenericParamDesc)x.Type).ToArray();

						var res = BuildVariations(array);
						
					}

					var configuredArgs = new List<TypeSpec>();

					for (int i = 0; i < sourceArgs.Length; i++)
					{
						var typeSpec = sourceArgs[i].Declaring;
						configuredArgs.Add(FillGeneric(typeSpec, configuredParentType.ConfiguredGenericParams));
					}

					var funcRef = _signaturesGenerator.CreateFunctionSiganture(blockDesc, GetRealTypeRef, source =>
					{
						return FillGeneric(source, configuredParentType.ConfiguredGenericParams);
					});

					var sourceData = _classMembersList[blockDesc][configuredParentType];
					_classMembersList[blockDesc][configuredParentType] = (funcRef, configuredArgs.ToArray());
				}
			}
		}

		private ITypeRef CreateTypeBody(ICodeGenerator codeGenerator, TypeApplication typeSpec)
		{
			ITypeRef typeRef;
			if (!typeSpec.Type.HasGenericParams)
			{
				typeRef = codeGenerator.CreateStructure(typeSpec.Type.Name);
			}
			else
			{
				var genericParams = typeSpec.ConfiguredGenericParams;
				string genericNameEnding = string.Join("__", genericParams.Select((x, i) => $"gp{i}{x.ToString("_")}"));
				typeRef = codeGenerator.CreateStructure($"{typeSpec.Type.Name}__{genericNameEnding}");
			}

			_typesList[typeSpec] = typeRef;

			var fieldsTypesRefs = new List<ITypeRef>();

			var fields = typeSpec.Type.Variables.Values.OrderBy(x => x.Order);
			foreach (var field in fields)
			{
				var fieldDeclaring = field.Declaring;
				if (fieldDeclaring.Type is GenericParamDesc gpd)
				{
					fieldDeclaring = typeSpec.ConfiguredGenericParams[gpd.ParamIndex];
				}

				var simpleTypeSpec = GetApplication(fieldDeclaring);
				var fieldTypeRef = _typesList[simpleTypeSpec];

				if (fieldTypeRef is TypeRefStub)
				{
					// Тело этого типа еще не создано, вызываем создание
					fieldTypeRef = CreateTypeBody(codeGenerator, simpleTypeSpec);
				}

				fieldsTypesRefs.Add(GetRealTypeRef(fieldDeclaring));
			}

			codeGenerator.FillStructureBody(typeRef, fieldsTypesRefs);

			return typeRef;
		}

		private List<TypeApplication[]> BuildVariations(GenericParamDesc[] genericParams)
		{
			var result = new List<TypeApplication[]>();
			result.Add(new TypeApplication[genericParams.Length]);

			for (int i = 0; i < genericParams.Length; i++)
			{
				var implementations = _genericParamsImplementations[genericParams[i]];

				int j = result.Count - 1;
				bool lineToFillExists = result[j][i].Type == null;

				while (j >= 0 && lineToFillExists)
				{
					TypeApplication[] currentLine = result[j];
					var enumerator = _genericParamsImplementations[genericParams[i]].GetEnumerator();
					try
					{
						enumerator.MoveNext();
						TypeApplication firstParamImpl = enumerator.Current;

						while (enumerator.MoveNext())
						{
							var paramImpl = enumerator.Current;

							var dublicate = new TypeApplication[currentLine.Length];
							Array.Copy(currentLine, dublicate, currentLine.Length);
							dublicate[i] = paramImpl;

							result.Add(dublicate);
						}

						currentLine[i] = firstParamImpl;
					}
					finally
					{
						if (enumerator is IDisposable disposable)
							disposable.Dispose();
					}



					//foreach (var paramImpl in _genericParamsImplementations[genericParams[i]])
					//{
					//	var dublicate = new TypeApplication[currentLine.Length];
					//	Array.Copy(currentLine, dublicate, currentLine.Length);
					//	dublicate[i] = paramImpl;

					//	result.Add(dublicate);
					//}

					j--;
					lineToFillExists = currentLine[i].Type == null;
				}
			}

			return result;
		}

		private TypeApplication GetApplication(TypeSpec source)
		{
			if (source.ConfiguredGenericParams.Length == 0 && source.Type.GenericParams.Count > 0)
			{
				return new TypeApplication(source.Type, source.Type.GenericParams.Select(x => new TypeSpec(x)).ToArray());
			}

			return new TypeApplication(source.Type, source.ConfiguredGenericParams);
		}
	}
}
