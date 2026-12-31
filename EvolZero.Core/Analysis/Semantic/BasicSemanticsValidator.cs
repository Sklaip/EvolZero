using EvolZero.Core.LogicModels.Expressions;
using EvolZero.Core.LogicModels.Statements;
using EvolZero.Core.MemebersModels;
using EvolZero.Core.Services;

namespace EvolZero.Core.Analysis.Semantic
{
	public class BasicSemanticsValidator
	{
		public const string COMPILATION_LAYER = "BasicSemanticsValidator";

		private readonly MembersFinder _membersFinder;
		private readonly TypeAnalyzer _typeAnalyzer;
		private readonly ErrorsBag _errorsBag;

		public TypeDesc VoidType => _membersFinder.VoidType;
		public TypeDesc BoolType => _membersFinder.BoolType;
		public TypeDesc ByteType => _membersFinder.ByteType;
		public TypeDesc SByteType => _membersFinder.SByteType;
		public TypeDesc ShortType => _membersFinder.ShortType;
		public TypeDesc UShortType => _membersFinder.UShortType;
		public TypeDesc IntType => _membersFinder.IntType;
		public TypeDesc UIntType => _membersFinder.UIntType;
		public TypeDesc LongType => _membersFinder.LongType;
		public TypeDesc ULongType => _membersFinder.ULongType;
		public TypeDesc FloatType => _membersFinder.FloatType;
		public TypeDesc DoubleType => _membersFinder.DoubleType;

		public BasicSemanticsValidator(MembersFinder membersFinder, TypeAnalyzer typeAnalyzer, ErrorsBag errorsBag)
		{
			_membersFinder = membersFinder;
			_typeAnalyzer = typeAnalyzer;
			_errorsBag = errorsBag;
		}

		public MethodDesc? LoadMethodDesc(ClassStatement currentClass, string funcName,
			List<(TypeSpec Type, string Name)> parameters, PositionInSources pos)
		{
			MethodDesc? methodDesc = null;

			_membersFinder.SetCurrentType(currentClass.TypeDesc);

			var functions = _membersFinder.FindMethod(currentClass.TypeDesc, funcName);
			if (functions == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0108",
					$"Метод '{funcName}' не найден в типе '{currentClass.TypeDesc.Name}'.", pos);
				_membersFinder.ClearCurrentType();
				return null;
			}

			methodDesc = _typeAnalyzer.FindSuitableFunction(functions, parameters.Select(x => x.Type), null, out _);

			_membersFinder.ClearCurrentType();

			if (methodDesc == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0109",
					$"Не найдена подходящая перегрузка метода '{funcName}' типа '{currentClass.TypeDesc.Name}' с аргументами ({FormatParameters(parameters)}).", pos);
			}

			return methodDesc;
		}

		public FuncDesc? LoadFuncDesc(string funcName, List<(TypeSpec Type, string Name)> parameters, PositionInSources pos)
		{
			FuncDesc? funcDesc = null;
			var functions = _membersFinder.FindFunction(funcName);
			if (functions == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0106",
					$"Функция '{funcName}' не найдена в текущем контексте.", pos);
				return null;
			}

			funcDesc = _typeAnalyzer.FindSuitableFunction(functions, parameters.Select(x => x.Type), null, out _);

			if (funcDesc == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0107",
					$"Не найдена подходящая перегрузка функции '{funcName}' с аргументами ({FormatParameters(parameters)}).", pos);
				return null;
			}

			return funcDesc;
		}

		public ConstructorDesc? LoadConstructorDesc(ClassStatement? currentClass, List<(TypeSpec Type, string Name)> parameters, PositionInSources pos)
		{
			ConstructorDesc? ctorDesc = null;
			if (currentClass == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0602",
					"Объявление конструктора вне класса недопустимо.", pos);
				return null;
			}

			var constructors = _membersFinder.FindConstructors(currentClass.TypeDesc);

			ctorDesc = _typeAnalyzer.FindSuitableConstructor(null, constructors, parameters.Select(x => x.Type));

			if (ctorDesc == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0110",
					$"Не найден подходящий конструктор типа '{currentClass.TypeDesc.Name}' с параметрами ({FormatParameters(parameters)}).", pos);
			}

			return ctorDesc;
		}

		public DestructorDesc? LoadDestructorDesc(ClassStatement? currentClass, PositionInSources pos)
		{
			DestructorDesc? dtorDesc = null;

			if (currentClass == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0602",
					"Объявление деструктора вне класса недопустимо.", pos);
				return null;
			}

			var destructors = _membersFinder.FindDesctructors(currentClass.TypeDesc);
			dtorDesc = _typeAnalyzer.FindSuitableDestructor(null, destructors);

			if (dtorDesc == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0111",
					$"Не найден подходящий деструктор типа '{currentClass.TypeDesc.Name}'.", pos);
			}

			return dtorDesc;
		}

		public void HandleIfStatementArgument(Expression condition, PositionInSources pos)
		{
			ValidateBoolCondition(condition, "if", pos);
		}

		public IfStatement? HandleIfElseStatement(Statement ifStatement, Expression condition, PositionInSources pos)
		{
			var parent = ifStatement as IfStatement;
			if (parent == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0602",
					"Блок 'else if' должен следовать за блоком 'if'.", pos);
			}

			ValidateBoolCondition(condition, "else if", pos);

			return parent;
		}

		public IfStatement? HandleElseStatement(Statement ifStatement, PositionInSources pos)
		{
			var parent = ifStatement as IfStatement;
			if (parent == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0602",
					"Блок 'else' должен следовать за блоком 'if'.", pos);
			}

			if (parent?.ElseStatement != null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0602",
					"У блока 'if' может быть только один блок 'else'.", pos);
			}

			return parent;
		}

		public void HandleWhileStatementArgument(Expression condition, PositionInSources pos)
		{
			ValidateBoolCondition(condition, "while", pos);
		}

		public bool CheckNeedCastReturnResult(IFunctionalBlockStatement functionalBlock, Expression returnResult, PositionInSources pos)
		{
			bool needCast = false;
			if (!_typeAnalyzer.CheckTypeMatching(functionalBlock.ReturnType, returnResult.ResultTypeSpec, out needCast))
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0202",
					$"Несовместимый тип возвращаемого значения: ожидается '{functionalBlock.ReturnType}', получен '{returnResult.ResultTypeSpec}'.", pos);
			}

			return needCast;
		}

		public FuncDesc? LoadFuncDescToCall(string name, Expression[] arguments, ClassStatement? currentClass,
			out TypeSpec?[] argumentsCasts, PositionInSources pos)
		{
			argumentsCasts = [];

			var functions = _membersFinder.FindFunction(name);
			if (functions == null)
			{
				if (currentClass == null)
				{
					_errorsBag.AddError(COMPILATION_LAYER, "CE0106",
						$"Функция '{name}' с аргументами ({FormatArguments(arguments)}) не найдена в текущем контексте.", pos);
				}

				return null;
			}

			FuncDesc? funcDesc = _typeAnalyzer.FindSuitableFunction(functions, arguments, null, out argumentsCasts);

			if (funcDesc == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0107",
					$"Не найдена подходящая перегрузка функции '{name}' с аргументами ({FormatArguments(arguments)}).", pos);
			}

			return funcDesc;
		}

		public MethodDesc? LoadMethodDescToCall(string name, Expression instanceGetting, Expression[] args,
			out TypeSpec?[] argumentsCasts, PositionInSources pos)
		{
			argumentsCasts = [];

			var funcs = _membersFinder.FindMethod(instanceGetting.ResultTypeSpec.Type, name);
			if (funcs == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0108",
					$"Метод '{name}' не найден в типе '{instanceGetting.ResultTypeSpec.Type.Name}'.", pos);
				return null;
			}

			var funcDesc = _typeAnalyzer.FindSuitableFunction(funcs, args, instanceGetting.ResultTypeSpec, out argumentsCasts);

			if (funcDesc == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0109",
					$"Не найдена подходящая перегрузка метода '{name}' типа '{instanceGetting.ResultTypeSpec.Type.Name}' с аргументами ({FormatArguments(args)}).", pos);
			}

			return funcDesc;
		}

		public bool ValidateUnsafeCall(IFunctionalBlockDesc desc, bool unsafeMode, PositionInSources pos)
		{
			if (!desc.IsUnsafe || unsafeMode) return true;

			_errorsBag.AddError(COMPILATION_LAYER, "CE0112",
				$"Вызов '{desc.Name}' с модификатором 'unsafe' допустим только в unsafe-блоке.", pos);
			return false;
		}

		public ConstructorDesc? LoadConstructorDescToCall(TypeSpec typeSpec, Expression[] args, out TypeSpec?[] argumentsCasts, PositionInSources pos)
		{
			ConstructorDesc? ctorDesc = null;
			var constructors = _membersFinder.FindConstructors(typeSpec.Type);

			ctorDesc = _typeAnalyzer.FindSuitableConstructor(typeSpec, constructors, args.Select(x => x.ResultTypeSpec), out argumentsCasts);

			if (ctorDesc == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0110",
					$"Не найден подходящий конструктор типа '{typeSpec}' с аргументами ({FormatArguments(args)}).", pos);
			}

			return ctorDesc;
		}

		public TypeDesc GetType(string name)
		{
			return _membersFinder.FindType(name);
		}

		public TypeDesc? TryLoadType(string typeName, TypeDesc? currentClass)
		{
			TypeDesc? res;

			if (currentClass != null)
			{
				_membersFinder.SetCurrentType(currentClass);
				res = _membersFinder.TryFindType(typeName);
				_membersFinder.ClearCurrentType();
			}
			else
			{
				res = _membersFinder.TryFindType(typeName);
			}

			return res;
		}

		public TypeDesc? LoadType(string typeName, TypeDesc? currentClass, PositionInSources pos)
		{
			TypeDesc? res = TryLoadType(typeName, currentClass);

			if (res == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0101",
					$"Тип '{typeName}' не найден в текущем контексте.", pos);
			}

			return res;
		}

		public void AddUsing(string nameSpace)
		{
			_membersFinder.AddUsing(nameSpace);
		}

		public void Using(string nameSpace, PositionInSources pos)
		{
			if (!_membersFinder.AddUsing(nameSpace))
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0102",
					$"Пространство имён '{nameSpace}' не найдено.", pos);
			}
		}

		public VariableDesc? LoadClassField(TypeSpec instanceType, string fieldName, PositionInSources pos)
		{
			if (!instanceType.Type.Variables.TryGetValue(fieldName, out VariableDesc variable))
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0105",
					$"Поле '{fieldName}' не найдено в типе '{instanceType.Type.Name}'.", pos);
				return null;
			}

			return variable;
		}

		public bool ValidateLocalVariableDeclaration(bool alreadyDeclared, string name, PositionInSources pos)
		{
			if (alreadyDeclared)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0303",
					$"Переменная с именем '{name}' уже объявлена в этом блоке.", pos);
				return false;
			}

			return true;
		}

		public void ReportNameNotFound(string name, PositionInSources pos)
		{
			_errorsBag.AddError(COMPILATION_LAYER, "CE0103",
				$"Имя '{name}' не существует в текущем контексте.", pos);
		}

		public void ReportFieldNotFound(PositionInSources pos)
		{
			_errorsBag.AddError(COMPILATION_LAYER, "CE0105",
				"Поле с указанным именем не найдено.", pos);
		}

		public void ValidateConstructorFieldInitialization(IEnumerable<(string Name, VariableDesc Field, bool IsInit)> fields, PositionInSources pos)
		{
			foreach (var (fieldName, field, isInit) in fields)
			{
				if (field.Declaring.IsRef && !isInit)
				{
					_errorsBag.AddError(COMPILATION_LAYER, "CE0302",
						$"Ссылочное поле '{fieldName}' должно быть инициализировано до выхода из конструктора.", pos);
				}
			}
		}

		public void ValidateAllPathsReturnValue(Statement statement, PositionInSources pos)
		{
			if (!statement.InevitableTerminating)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0304",
					"Не все пути выполнения возвращают значение.", pos);
			}
		}

		public bool ValidateReferenceQualifier(Expression expression, TypeSpec targetType)
		{
			if (expression is not DoNotAutoDereferenceIfPointerExpression referenceExpression)
				return true;

			if (!targetType.IsRef)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0401",
					$"Квалификатор 'ref'/'refo' можно применять только к ссылочному типу, получен тип '{targetType}'.", expression.Pos);
				return false;
			}

			if ((targetType.IsRef && !targetType.IsOwner) && !referenceExpression.IsBorrow)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0402",
					$"Для заимствованной ссылки (ref) требуется квалификатор 'ref', но использован 'refo' (тип '{targetType}').", expression.Pos);
				return false;
			}

			if ((targetType.IsRef && targetType.IsOwner) && referenceExpression.IsBorrow)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0402",
					$"Для владеющей ссылки (refo) требуется квалификатор 'refo', но использован 'ref' (тип '{targetType}').", expression.Pos);
				return false;
			}

			return true;
		}

		public bool ValidateReferenceQualifiers(Expression[] arguments, Argument[] parameters)
		{
			int count = Math.Min(arguments.Length, parameters.Length);

			for (int i = 0; i < count; i++)
			{
				if (!ValidateReferenceQualifier(arguments[i], parameters[i].Declaring))
					return false;
			}

			return true;
		}

		public bool ValidateObjectInitializerUsage(TypeSpec type, Expression? objInitializer, PositionInSources pos)
		{
			if (objInitializer != null && !type.IsArray)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0503",
					$"Инициализатор объекта не поддерживается для типа '{type}'; он допустим только для массивов.", pos);
				return false;
			}

			return ValidateRequiredArrayInitializer(type, objInitializer, pos);
		}

		public bool ValidateRequiredArrayInitializer(TypeSpec type, Expression? objInitializer, PositionInSources pos)
		{
			if (type.IsArray && type.RequiresInitialization() && objInitializer == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0504",
					$"Тип '{type}' требует явную инициализацию объекта.", pos);
				return false;
			}

			return true;
		}

		public bool ValidateQualifiedTypeArguments(TypeSpec type, Expression[]? args, PositionInSources pos)
		{
			if (type.QualifiersExists && args != null && args.Length > 0)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0601",
					$"Попытка передавать аргументы конструктора при использовании квалифицированного типа '{type}'.", pos);
				return false;
			}

			return true;
		}

		public bool ValidateConstructorArguments(Expression[]? args, PositionInSources pos)
		{
			if (args == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0601",
					"Некорректный вызов конструктора: отсутствует список аргументов.", pos);
				return false;
			}

			return true;
		}

		public bool ValidateObjectInitializer(ObjectInitializerExpression expr, TypeSpec arrayType,
			PositionInSources pos, out TypeSpec cellType, out bool[] needCasts)
		{
			cellType = default;
			needCasts = [];

			if (!arrayType.IsArray || (arrayType.Qualifiers[0] is not ArrayQualifier arrQualifier))
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0503",
					$"Инициализатор массива поддерживается только для массивов, получен тип '{arrayType}'.", pos);
				return false;
			}

			if (arrQualifier.Size != (uint)expr.Expressions.Count)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0502",
					$"Неверное количество элементов в инициализаторе массива: ожидается {arrQualifier.Size}, получено {expr.Expressions.Count}.", pos);
				return false;
			}

			cellType = arrayType.MakeNoArray();
			needCasts = new bool[expr.Expressions.Count];

			for (int i = 0; i < expr.Expressions.Count; i++)
			{
				Expression childExpr = expr.Expressions[i];
				if (childExpr is StubForErrorExpression) continue; // ошибка в дочернем выражении уже сообщена

				if (!_typeAnalyzer.CheckTypeMatching(cellType, childExpr.ResultTypeSpec, out bool needCast))
				{
					_errorsBag.AddError(COMPILATION_LAYER, "CE0201",
						$"Несовместимый тип элемента инициализатора массива: ожидается '{cellType}', получен '{childExpr.ResultTypeSpec}'.", pos);
					return false;
				}

				needCasts[i] = needCast;
			}

			return true;
		}

		public bool ValidateArrayAccess(TypeSpec arrayType, PositionInSources pos)
		{
			if (!arrayType.IsArray)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0501",
					$"Обращение по индексу недопустимо: тип '{arrayType}' не является массивом.", pos);
				return false;
			}

			return true;
		}

		private static bool IsLValueTarget(Expression expr, bool allowDoNotAutoDereference)
		{
			return expr is VariableAccessExpression
				or StructureFieldAccessExpression
				or ArrayCellAccessExpression
				or PointerDereferenceExpression
				or VariableCreatingExpression
				|| (allowDoNotAutoDereference && expr is DoNotAutoDereferenceIfPointerExpression);
		}

		public bool ValidateRefOperand(Expression expr, PositionInSources pos)
		{
			if (!IsLValueTarget(expr, false))
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0403",
					"Брать ссылку можно только с переменной, поля или элемента массива.", pos);
				return false;
			}

			return true;
		}

		public bool ValidateExchangeTarget(Expression target, PositionInSources pos)
		{
			if (!IsLValueTarget(target, true))
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0405",
					"Оператор '<-' можно применять только к переменной, полю или элементу массива.", pos);
				return false;
			}

			return true;
		}

		public bool ValidateExchangeTypes(TypeSpec target, TypeSpec value, out bool needCast, PositionInSources pos)
		{
			if (!_typeAnalyzer.CheckTypeMatching(target, value, out needCast))
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0201",
					$"Попытка выполнить обмен значениями несовместимых типов: цель имеет тип '{target}', значение имеет тип '{value}'.", pos);
				return false;
			}

			return true;
		}

		public bool ValidateAssignmentTypes(TypeSpec target, TypeSpec value, out bool needCast, PositionInSources pos)
		{
			if (!_typeAnalyzer.CheckTypeMatching(target, value, out needCast))
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0201",
					$"Попытка присвоить значение типа '{value}' переменной/полю типа '{target}'.", pos);
				return false;
			}

			return true;
		}

		public bool ValidateReassignment(bool bothSourcesAreRef, bool unsafeMode, Expression left, Expression right, PositionInSources pos)
		{
			if (bothSourcesAreRef && !left.ResultTypeSpec.IsRef && !right.ResultTypeSpec.IsRef)
			{
				if (!(left.ResultTypeSpec.Type.IsBaseType && right.ResultTypeSpec.Type.IsBaseType) && !unsafeMode)
				{
					_errorsBag.AddError(COMPILATION_LAYER, "CE0404",
						$"Переназначение ссылки на составной тип без квалификатора допускается только в unsafe-контексте (тип слева: '{left.ResultTypeSpec}', тип справа: '{right.ResultTypeSpec}').", pos);
					return false;
				}
			}

			return true;
		}

		public bool ValidateCast(Expression expr, TypeSpec toType, bool unsafeMode, PositionInSources pos)
		{
			if (unsafeMode) return true;

			if (toType.ArrayExists)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0204",
					$"В безопасном контексте запрещено приведение к массивному типу '{toType}'.", pos);
				return false;
			}

			TypeSpec fromType = expr.ResultTypeSpec;
			bool fromNumeric = fromType.Type is IntegerTypeDesc or FloatTypeDesc;
			bool toNumeric = toType.Type is IntegerTypeDesc or FloatTypeDesc;
			if (fromNumeric && toNumeric)
				return true;

			bool fromIsPointer = fromType.IsRef;
			bool toIsPointer = toType.IsRef;
			bool fromIsInt = fromType.Type is IntegerTypeDesc;
			bool toIsInt = toType.Type is IntegerTypeDesc;
			if ((fromIsPointer && toIsPointer) || (fromIsInt && toIsPointer) || (fromIsPointer && toIsInt))
				return true;

			if (!_typeAnalyzer.SoftCheckTypeMatching(fromType, toType))
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0204",
					$"В безопасном контексте запрещено приведение несовместимых типов: '{fromType}' к '{toType}'.", pos);
				return false;
			}

			return true;
		}

		public bool ValidateArithmeticOperands(TypeSpec left, TypeSpec right, string operand, PositionInSources pos)
		{
			bool leftNumeric = left.Type is IntegerTypeDesc or FloatTypeDesc;
			bool rightNumeric = right.Type is IntegerTypeDesc or FloatTypeDesc;
			if (!leftNumeric || !rightNumeric)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0201",
					$"Арифметическая операция '{operand}' поддерживается только для числовых типов, получены '{left}' и '{right}'.", pos);
				return false;
			}

			if (!CanApplyNumericBinaryOperation(left, right))
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0201",
					$"Операнды арифметической операции '{operand}' имеют несовместимые числовые типы '{left}' и '{right}'.", pos);
				return false;
			}

			return true;
		}

		public bool? ClassifyComparison(TypeSpec left, TypeSpec right, PositionInSources pos)
		{
			bool leftNumeric = left.Type is IntegerTypeDesc or FloatTypeDesc;
			bool rightNumeric = right.Type is IntegerTypeDesc or FloatTypeDesc;
			if (!leftNumeric || !rightNumeric || !CanApplyNumericBinaryOperation(left, right))
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0201",
					$"Операнды сравнения должны иметь совместимые числовые типы, получены '{left}' и '{right}'.", pos);
				return null;
			}

			if (left.Type is FloatTypeDesc || right.Type is FloatTypeDesc)
				return true; // для float signed не используется

			// Определяем знаковость общего целого типа.
			var common = GetCommonIntegerType(left, right);
			return !IsUnsignedInteger(common);
		}

		public bool ValidateLogicalAndOperands(TypeSpec left, TypeSpec right, PositionInSources pos)
		{
			var boolType = TypeNameToTypeDesc("bool");
			if (left.Type != boolType || right.Type != boolType)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0201",
					$"Операнды логической операции '&&' должны иметь тип 'bool', получены '{left}' и '{right}'.", pos);
				return false;
			}

			return true;
		}

		public bool ValidateLogicalOrOperands(TypeSpec left, TypeSpec right, PositionInSources pos)
		{
			var boolType = TypeNameToTypeDesc("bool");
			if (left.Type != boolType || right.Type != boolType)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0201",
					$"Операнды логической операции '||' должны иметь тип 'bool', получены '{left}' и '{right}'.", pos);
				return false;
			}

			return true;
		}

		public bool ValidateBitOperationOperands(TypeSpec left, TypeSpec right, PositionInSources pos)
		{
			var boolType = TypeNameToTypeDesc("bool");
			bool isValidType = left.Type == boolType || left.Type is IntegerTypeDesc;

			if (left.Type != right.Type || !isValidType)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0201",
					$"Операнды битовой операции должны иметь одинаковый целочисленный тип или 'bool', получены '{left}' и '{right}'.", pos);
				return false;
			}

			return true;
		}

		public bool ValidateBitNotOperand(TypeSpec exprType, PositionInSources pos)
		{
			var boolType = TypeNameToTypeDesc("bool");
			if (exprType.Type != boolType && exprType.Type is not IntegerTypeDesc)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0201",
					$"Оператор побитового отрицания '~' требует операнд целочисленного типа или 'bool', получен '{exprType}'.", pos);
				return false;
			}

			return true;
		}

		public bool ValidateStringLiteral(string str, PositionInSources pos)
		{
			if (str[0] != '"' || str[str.Length - 1] != '"')
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0603",
					"Некорректный строковый литерал.", pos);
				return false;
			}

			return true;
		}

		public bool ValidateQualifier(Expression expr, Qualifier[] qualifier, out bool isBorrowRef, PositionInSources pos)
		{
			isBorrowRef = qualifier.Length == 1;

			if (!((qualifier.Length == 1 && qualifier[0] is ReferenceQualifier)
				|| (qualifier.Length == 2 && qualifier[0] is OwnQualifier && qualifier[1] is ReferenceQualifier)))
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0401",
					"Допустимы только квалификаторы ссылки 'ref', 'refo' или 'own ref'.", pos);
				return false;
			}

			if (expr is StubForErrorExpression)
				return false;

			if (!expr.ResultTypeSpec.IsRef)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0401",
					$"Квалификатор 'ref'/'refo' можно применять только к ссылке, получен тип '{expr.ResultTypeSpec}'.", pos);
				return false;
			}

			return true;
		}

		public void CheckInitializable(Expression? expr, PositionInSources pos)
		{
			if (expr == null) return;
			if (expr is IInitializableExpresion initializable && !initializable.IsInitialized)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0301",
					"Использование неинициализированного значения.", pos);
			}
		}

		public void CheckInitializable(IEnumerable<Expression>? exprs, PositionInSources pos)
		{
			if (exprs == null) return;
			foreach (var expr in exprs)
			{
				CheckInitializable(expr, pos);
			}
		}

		public bool IsSignedInteger(TypeSpec typeSpec)
		{
			var t = typeSpec.Type;
			return ReferenceEquals(t, SByteType) || ReferenceEquals(t, ShortType) || ReferenceEquals(t, IntType) || ReferenceEquals(t, LongType);
		}

		public bool IsUnsignedInteger(TypeSpec typeSpec)
		{
			var t = typeSpec.Type;
			return ReferenceEquals(t, ByteType) || ReferenceEquals(t, UShortType) || ReferenceEquals(t, UIntType) || ReferenceEquals(t, ULongType);
		}

		/// <summary>
		/// Проверяет если тип числа меньше чем int (то есть byte, sbyte, short, ushort)
		/// </summary>
		public bool IsSmallInteger(TypeSpec typeSpec)
		{
			var t = typeSpec.Type;
			return ReferenceEquals(t, ByteType) || ReferenceEquals(t, SByteType) || ReferenceEquals(t, ShortType) || ReferenceEquals(t, UShortType);
		}

		private bool CanApplyNumericBinaryOperation(TypeSpec left, TypeSpec right)
		{
			if (left.Type is FloatTypeDesc || right.Type is FloatTypeDesc)
			{
				if (left.Type is IntegerTypeDesc && !CanImplicitlyConvertIntegerToFloat(left, right))
					return false;
				if (right.Type is IntegerTypeDesc && !CanImplicitlyConvertIntegerToFloat(right, left))
					return false;
				return true;
			}

			return TryGetCommonIntegerType(left, right, out _);
		}

		public bool CanImplicitlyConvertIntegerToFloat(TypeSpec intType, TypeSpec floatType)
		{
			var i = intType.Type;
			var f = floatType.Type;

			// если это double, то к нему не явно могут быть приведены byte, sbyte, short, ushort, int, uint
			if (ReferenceEquals(f, DoubleType))
			{
				return ReferenceEquals(i, ByteType) || ReferenceEquals(i, SByteType) || ReferenceEquals(i, ShortType)
					|| ReferenceEquals(i, UShortType) || ReferenceEquals(i, IntType) || ReferenceEquals(i, UIntType);
			}

			// если это float, то к нему неявно могут быть приведены byte, sbyte, short, ushort
			if (ReferenceEquals(f, FloatType))
			{
				return ReferenceEquals(i, ByteType) || ReferenceEquals(i, SByteType) || ReferenceEquals(i, ShortType) || ReferenceEquals(i, UShortType);
			}				

			return false;
		}

		public TypeSpec GetCommonNumericType(TypeSpec left, TypeSpec right)
		{
			// если один из типов число с плавающей точкой
			if (left.Type is FloatTypeDesc || right.Type is FloatTypeDesc)
			{
				//если второй тип это целое число, то проверяем может ли оно быть неявно приведено к первому числу (которое с плавающей точкой) 
				if (left.Type is IntegerTypeDesc && !CanImplicitlyConvertIntegerToFloat(left, right))
					return left;
				if (right.Type is IntegerTypeDesc && !CanImplicitlyConvertIntegerToFloat(right, left))
					return left;

				//если второй тип это double, то возвращаем double
				if (ReferenceEquals(left.Type, DoubleType) || ReferenceEquals(right.Type, DoubleType))
					return new TypeSpec(DoubleType);

				return new TypeSpec(FloatType);
			}

			// если числа одинаковы: если они меньше чем int, то результатом делаем int, иначе оставляем тип как был
			if (left.Equals(right))
				return IsSmallInteger(left) ? new TypeSpec(IntType) : left;

			if (TryGetCommonIntegerType(left, right, out var common))
				return common;

			return left;
		}

		private TypeSpec GetCommonIntegerType(TypeSpec left, TypeSpec right)
		{
			TryGetCommonIntegerType(left, right, out var common);
			return common;
		}

		private bool TryGetCommonIntegerType(TypeSpec left, TypeSpec right, out TypeSpec common)
		{
			var l = left.Type;
			var r = right.Type;

			// если один из типов ulong
			if (ReferenceEquals(l, ULongType) || ReferenceEquals(r, ULongType))
			{
				// если оба ulong, то возвращаем ulong
				if (ReferenceEquals(l, ULongType) && ReferenceEquals(r, ULongType)) 
				{ 
					common = left; 
					return true; 
				}

				// если второй тип byte, ushort, uint (беззнаковый) то возвращаем ulong
				var other = ReferenceEquals(l, ULongType) ? r : l;
				if (ReferenceEquals(other, ByteType) || ReferenceEquals(other, UShortType) || ReferenceEquals(other, UIntType))
				{
					common = new TypeSpec(ULongType);
					return true;
				}

				// общий тип не может быть выведен, на похуй возвращаем левый тип и false
				common = left;
				return false;
			}

			//если один из типов long, то возвращаем long
			if (ReferenceEquals(l, LongType) || ReferenceEquals(r, LongType)) 
			{ 
				common = new TypeSpec(LongType); 
				return true; 
			}

			//если один из типов uint
			if (ReferenceEquals(l, UIntType) || ReferenceEquals(r, UIntType))
			{
				//если другой тип sbyte, short или int (знаковый), то возвращаем long
				var other = ReferenceEquals(l, UIntType) ? r : l;
				if (ReferenceEquals(other, SByteType) || ReferenceEquals(other, ShortType) || ReferenceEquals(other, IntType))
				{
					common = new TypeSpec(LongType);
					return true;
				}

				// другой тип byte, ushort, uint (беззнаковый), возвращаем uint
				common = new TypeSpec(UIntType);
				return true;
			}

			//в иных случаях просто возвращаем int
			common = new TypeSpec(IntType);
			return true;
		}

		public void ReportError(string message, PositionInSources pos)
		{
			_errorsBag.AddError(COMPILATION_LAYER, "CE0099", message, pos);
		}

		private TypeDesc TypeNameToTypeDesc(string typeName)
		{
			return _membersFinder.FindType(typeName);
		}

		private void ValidateBoolCondition(Expression condition, string context, PositionInSources pos)
		{
			if (condition.ResultTypeSpec.Type != TypeNameToTypeDesc("bool"))
			{
				_errorsBag.AddError(COMPILATION_LAYER, "CE0203",
					$"Условие в '{context}' должно иметь тип 'bool', получен тип '{condition.ResultTypeSpec}'.", pos);
			}
		}

		private static string FormatArguments(IEnumerable<Expression> arguments)
		{
			return string.Join(", ", arguments.Select(x => x.ResultTypeSpec.ToString()));
		}

		private static string FormatParameters(IEnumerable<(TypeSpec Type, string Name)> parameters)
		{
			return string.Join(", ", parameters.Select(x => x.Type.ToString()));
		}
	}
}
