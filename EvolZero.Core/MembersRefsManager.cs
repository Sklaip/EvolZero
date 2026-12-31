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

        private Dictionary<TypeApplication, ITypeRef> _typesList;
        private Dictionary<TypeDesc, HashSet<TypeApplication>> _genericTypesImplementations = new();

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

            foreach (var type in table.Types.Values)
            {
                foreach (var field in type.Variables.Values)
                {
                    AddTypeIfGeneric(field.Declaring);
                }
            }
        }

        public void AddClassMember(IFunctionalBlockDesc func, TypeDesc parentType)
        {
            AddClassMembers([func], parentType);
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
                if (!_typesList.TryAdd(application, _typeStub)) return;

                if (!HasUnresolvedGenericParams(application))
                {
                    if (!_genericTypesImplementations.TryGetValue(application.Type, out var existingVariations))
                    {
                        existingVariations = new();
                        _genericTypesImplementations[application.Type] = existingVariations;
                    }

                    existingVariations.Add(application);
                }

                for (int i = 0; i < typeSpec.ConfiguredGenericParams.Length; i++)
                {
                    AddTypeIfGeneric(typeSpec.ConfiguredGenericParams[i]);
                }
            }
        }

        public void AddFuncIfGeneric(IFunctionalBlockDesc func, TypeSpec parentTypeSpec)
        {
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

        private Qualifier[] CombineQualifiers(Qualifier[] left, Qualifier[] right)
        {
            return left.Where(x => x.IsPhysical).Concat(right).ToArray();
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

                var filler = fillers[generic.ParamIndex];
                return new TypeSpec(filler.Type, CombineQualifiers(source.Qualifiers, filler.Qualifiers), filler.ConfiguredGenericParams);
            }
            else if (source.ConfiguredGenericParams.Length > 0) // если это тип у которого установлены дженерик параметры, то каждый из них тоже прогоняем через эту функцию на случай если у него самого есть незаполненные дженерик параметры
            {
                var filledGenerics = source.ConfiguredGenericParams.Select(x => FillGeneric(x, fillers)).ToArray();
                return new TypeSpec(source.Type, source.Qualifiers, filledGenerics);
            }
            else if (source.Type.HasGenericParams) // если это дженерик тип и дженерик параметры не заполнены то тупо заполняем их массивом fillers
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

        public IFuncRefData GetFunctionalBlockRef(IFunctionalBlockDesc desc, TypeSpec? parentType, TypeSpec[]? genericFillers)
        {
            if (parentType != null)
            {
                if (genericFillers != null)
                {
                    parentType = FillGeneric(parentType.Value, genericFillers);
                }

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
            if (_classMembersList.TryGetValue(desc, out Dictionary<TypeApplication, (IFuncRefData refData, TypeSpec[] configuredArgs)>? refs))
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
                if (!_singleFunctions.ContainsKey(desc)) return new();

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
                if ((typeRef is not TypeRefStub) || HasUnresolvedGenericParams(type)) continue;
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
                BuildFuntion(blockDesc, refs);
            }
        }

        private void BuildFuntion(IFunctionalBlockDesc blockDesc,
            Dictionary<TypeApplication, (IFuncRefData refData, TypeSpec[] configuredArgs)> implementations)
        {
            Argument[] sourceArgs = blockDesc.Arguments;

            // TODO: написать дженерик где T будет использоваться только для возвращаемого типа и посмотреть где отъебнет
            foreach (TypeApplication configuredParentType in implementations.Keys.ToArray())
            {
                if (HasUnresolvedGenericParams(configuredParentType))
                {
                    implementations.Remove(configuredParentType);

                    if (!_genericTypesImplementations.TryGetValue(configuredParentType.Type, out var existingVariations))
                    {
                        continue;
                    }

                    foreach (TypeApplication variation in existingVariations)
                    {
                        if (!IsMatchingGenericApplication(configuredParentType, variation))
                        {
                            continue;
                        }

                        if (implementations.TryGetValue(variation, out var existing) && existing.refData is not FuncRefDataStub)
                        {
                            continue;
                        }

                        CreateFuncSignature(sourceArgs, variation.ConfiguredGenericParams, blockDesc, variation);
                    }
                }
                else
                {
                    if (implementations.TryGetValue(configuredParentType, out var existing) && existing.refData is not FuncRefDataStub)
                    {
                        continue;
                    }

                    CreateFuncSignature(sourceArgs, configuredParentType.ConfiguredGenericParams, blockDesc, configuredParentType);
                }
            }
        }

        private void CreateFuncSignature(Argument[] sourceArgs, TypeSpec[] сonfiguredGenericParams,
            IFunctionalBlockDesc blockDesc, TypeApplication configuredParentType)
        {
            var configuredArgs = new List<TypeSpec>();

            for (int i = 0; i < sourceArgs.Length; i++)
            {
                var typeSpec = sourceArgs[i].Declaring;
                configuredArgs.Add(FillGeneric(typeSpec, сonfiguredGenericParams));
            }

            var funcRef = _signaturesGenerator.CreateFunctionSiganture(blockDesc, GetRealTypeRef, source =>
            {
                return FillGeneric(source, сonfiguredGenericParams);
            });

            _classMembersList[blockDesc][configuredParentType] = (funcRef, configuredArgs.ToArray());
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
                var fieldDeclaring = FillGeneric(field.Declaring, typeSpec.ConfiguredGenericParams);
                //AddTypeIfGeneric(fieldDeclaring);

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

        private static bool HasUnresolvedGenericParams(TypeApplication typeApplication)
        {
            if (typeApplication.Type is GenericParamDesc) return true;
            if (typeApplication.Type.HasGenericParams && typeApplication.ConfiguredGenericParams.Length == 0) return true;

            for (int i = 0; i < typeApplication.ConfiguredGenericParams.Length; i++)
            {
                if (HasUnresolvedGenericParams(typeApplication.ConfiguredGenericParams[i]))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasUnresolvedGenericParams(TypeSpec typeSpec)
        {
            if (typeSpec.Type is GenericParamDesc) return true;
            if (typeSpec.Type.HasGenericParams && typeSpec.ConfiguredGenericParams.Length == 0) return true;

            for (int i = 0; i < typeSpec.ConfiguredGenericParams.Length; i++)
            {
                if (HasUnresolvedGenericParams(typeSpec.ConfiguredGenericParams[i]))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsMatchingGenericApplication(TypeApplication template, TypeApplication candidate)
        {
            if (template.Type != candidate.Type) return false;
            if (template.ConfiguredGenericParams.Length != candidate.ConfiguredGenericParams.Length) return false;

            var matchedParams = new Dictionary<GenericParamDesc, TypeSpec>();
            for (int i = 0; i < template.ConfiguredGenericParams.Length; i++)
            {
                if (!MatchTypeSpec(template.ConfiguredGenericParams[i], candidate.ConfiguredGenericParams[i], matchedParams))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool MatchTypeSpec(TypeSpec template, TypeSpec candidate, Dictionary<GenericParamDesc, TypeSpec> matchedParams)
        {
            if (!HasUnresolvedGenericParams(template))
            {
                return template.Equals(candidate);
            }

            if (template.Type is GenericParamDesc genericParam)
            {
                if (!TryExtractBoundQualifiers(template, candidate, out var remainingQualifiers))
                {
                    return false;
                }

                var boundType = !template.PhysicalQualifiersExists
                    ? candidate
                    : new TypeSpec(candidate.Type, remainingQualifiers, candidate.ConfiguredGenericParams);

                if (matchedParams.TryGetValue(genericParam, out var existingType))
                {
                    return existingType.Equals(boundType);
                }

                matchedParams[genericParam] = boundType;
                return true;
            }

            if (template.Type != candidate.Type || !template.QualifiersEquals(candidate) ||
                template.ConfiguredGenericParams.Length != candidate.ConfiguredGenericParams.Length)
            {
                return false;
            }

            for (int i = 0; i < template.ConfiguredGenericParams.Length; i++)
            {
                if (!MatchTypeSpec(template.ConfiguredGenericParams[i], candidate.ConfiguredGenericParams[i], matchedParams))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool TryExtractBoundQualifiers(TypeSpec template, TypeSpec candidate, out Qualifier[] remainingQualifiers)
        {
            if (!template.PhysicalQualifiersExists)
            {
                remainingQualifiers = candidate.Qualifiers;
                return true;
            }

            var templatePhysical = template.Qualifiers.Where(x => x.IsPhysical).ToArray();
            if (candidate.Qualifiers.Length < templatePhysical.Length)
            {
                remainingQualifiers = [];
                return false;
            }

            int matchedCount = 0;
            int lastMatchedIndex = -1;

            for (int i = 0; i < candidate.Qualifiers.Length && matchedCount < templatePhysical.Length; i++)
            {
                if (!candidate.Qualifiers[i].IsPhysical) continue;
                if (!Equals(candidate.Qualifiers[i], templatePhysical[matchedCount]))
                {
                    remainingQualifiers = [];
                    return false;
                }

                matchedCount++;
                lastMatchedIndex = i;
            }

            if (matchedCount < templatePhysical.Length)
            {
                remainingQualifiers = [];
                return false;
            }

            remainingQualifiers = candidate.Qualifiers
                .Where((q, index) => index > lastMatchedIndex || !q.IsPhysical)
                .ToArray();
            return true;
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