using EvolZero.Core.LogicModels.Expressions;
using EvolZero.Core.LogicModels.Statements;
using EvolZero.Core.MemebersModels;

namespace EvolZero.Core.Analysis.Semantic
{
	public class BasicSemanticsValidator
	{
		public const string COMPILATION_LAYER = "BasicSemanticsValidator";

		private readonly MembersFinder _membersFinder;
		private readonly TypeAnalyzer _typeAnalyzer;
		private readonly ErrorsBag _errorsBag;

		public TypeDesc IntType => _membersFinder.IntType;
		public TypeDesc LongType => _membersFinder.LongType;
		public TypeDesc ULongType => _membersFinder.ULongType;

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
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "A function with that name was not found", pos);
				return null;
			}

			methodDesc = _typeAnalyzer.FindSuitableFunction(functions, parameters.Select(x => x.Type), null, out _);

			_membersFinder.ClearCurrentType();

			if (methodDesc == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "Function overload with specified arguments could not be found", pos);
			}

			return methodDesc;
		}

		public FuncDesc? LoadFuncDesc(string funcName, List<(TypeSpec Type, string Name)> parameters, PositionInSources pos)
		{
			FuncDesc? funcDesc = null;
			var functions = _membersFinder.FindFunction(funcName);
			if (functions == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "A function with that name was not found", pos);
				return null;
			}

			funcDesc = _typeAnalyzer.FindSuitableFunction(functions, parameters.Select(x => x.Type), null, out _);

			if (funcDesc == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "Function overload with specified arguments could not be found", pos);
				return null;
			}

			return funcDesc;
		}

		public ConstructorDesc? LoadConstructorDesc(ClassStatement? currentClass,  List<(TypeSpec Type, string Name)> parameters, PositionInSources pos)
		{
			ConstructorDesc? ctorDesc = null;
			if (currentClass == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "Declaring a constructor outside of a class is not allowed", pos);
				return null;
			}

			var constructors = _membersFinder.FindConstructors(currentClass.TypeDesc);

			ctorDesc = _typeAnalyzer.FindSuitableConstructor(null, constructors, parameters.Select(x => x.Type));

			if (ctorDesc == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "Constructor with specified arguments could not be found", pos);
			}

			return ctorDesc;
		}

		public DestructorDesc? LoadDestructorDesc(ClassStatement? currentClass,  PositionInSources pos)
		{
			DestructorDesc? dtorDesc = null;

			if (currentClass == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "Declaring a constructor outside of a class is not allowed", pos);
				return null;
			}

			var destructors = _membersFinder.FindDesctructors(currentClass.TypeDesc);
			dtorDesc = _typeAnalyzer.FindSuitableDestructor(null, destructors);

			if (dtorDesc == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "Destructor with specified arguments could not be found", pos);
			}

			return dtorDesc;
		}

		public void ReportError(string message, PositionInSources pos)
		{
			_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", message, pos);
		}

		public void ReportError(string code, string message, PositionInSources pos)
		{
			_errorsBag.AddError(COMPILATION_LAYER, code, message, pos);
		}

		public bool ValidateConstType(TypeSpec declaring, PositionInSources pos)
		{
			if (!declaring.Type.IsBaseType || declaring.IsRef || declaring.QualifiersExists || declaring.Type.Name == "void")
			{
				_errorsBag.AddError(COMPILATION_LAYER, "C001", "Const can only be a primitive type", pos);
				return false;
			}
			return true;
		}

		public void ReportConstMissingInitializer(PositionInSources pos)
		{
			_errorsBag.AddError(COMPILATION_LAYER, "C002", "Const must have an initializer", pos);
		}

		public bool ValidateConstAssignmentTarget(bool isConstTarget, bool isField, PositionInSources pos)
		{
			if (!isConstTarget) return true;
			_errorsBag.AddError(COMPILATION_LAYER, "C003", isField ? "Cannot assign to const field" : "Cannot assign to const variable", pos);
			return false;
		}

		public void ReportConstInitializerNotCompileTime(PositionInSources pos)
		{
			_errorsBag.AddError(COMPILATION_LAYER, "C004", "Const initializer must be a compile-time constant expression", pos);
		}

		public void ReportConstTypeMismatch(PositionInSources pos)
		{
			_errorsBag.AddError(COMPILATION_LAYER, "C005", "Cannot assign a value of the specified type to const", pos);
		}

		public bool ValidateConstArraySize(bool evaluatedAsInt, bool isNegative, PositionInSources pos)
		{
			if (!evaluatedAsInt)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "C006", "Array size must be a compile-time integer constant", pos);
				return false;
			}
			if (isNegative)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "C007", "Array size must be non-negative", pos);
				return false;
			}
			return true;
		}

		public void HandleIfStatementArgument(Expression condition, PositionInSources pos)
		{
			if (condition.ResultTypeSpec.Type != TypeNameToTypeDesc("bool"))
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "The expression passed to 'if' must be of type bool", pos);
			}
		}

		public IfStatement? HandleIfElseStatement(Statement ifStatement, Expression condition, PositionInSources pos)
		{
			var parent = ifStatement as IfStatement;
			if (parent == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "Блок else if должен соответствовать блоку if", pos);
			}

			if (condition.ResultTypeSpec.Type != TypeNameToTypeDesc("bool"))
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "The expression passed to 'if' must be of type bool", pos);
			}

			return parent;
		}

		public IfStatement? HandleElseStatement(Statement ifStatement, PositionInSources pos)
		{
			var parent = ifStatement as IfStatement;
			if (parent == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "Блок else if должен соответствовать блоку if", pos);
			}

			if (parent?.ElseStatement != null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "Блоку if должен соответствовать один блок else", pos);
			}

			return parent;
		}

		public void HandleWhileStatementArgument(Expression condition, PositionInSources pos)
		{
			if (condition.ResultTypeSpec.Type != TypeNameToTypeDesc("bool"))
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "The expression passed to 'while' must be of type bool", pos);
			}
		}

		public bool CheeckNeedCastReturnResult(IFunctionalBlockStatement functionalBlock, Expression returnResult, PositionInSources pos)
		{
			bool needCast = false;
			if (!_typeAnalyzer.CheckTypeMatching(functionalBlock.ReturnType, returnResult.ResultTypeSpec, out needCast))
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "Invalid return type", pos);
			}

			return needCast;
		}

		public FuncDesc? LoadFuncDescToCall(string name, Expression[] arguments, ClassStatement? currentClass, 
			out TypeSpec?[] argumentsCasts, PositionInSources pos)
		{
			argumentsCasts = null;

			// TODO: внутри класса при вызове метода выдавать ошибку если сигнатура вызываемого метода пересекается с сигнатурой какой-то внешней функции
			var functions = _membersFinder.FindFunction(name);
			if (functions == null)
			{
				if (currentClass == null)
				{
					_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", $"Функция с именем {name} не существует в данном контексте.", pos);
				}

				return null;
			}

			FuncDesc? funcDesc = _typeAnalyzer.FindSuitableFunction(functions, arguments.Select(x => x.ResultTypeSpec), null, out argumentsCasts);

			if (funcDesc == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", $"Отсутствует перегрузка функции {name} с требуемыми аргументами.", pos);
			}

			return funcDesc;
		}

		public MethodDesc? LoadMethodDescToCall(string name, Expression instanceGetting, Expression[] args,
			out TypeSpec?[] argumentsCasts, PositionInSources pos)
		{
			argumentsCasts = [];

			// TODO: проверить instanceGetting на валидность
			var funcs = _membersFinder.FindMethod(instanceGetting.ResultTypeSpec.Type, name);
			if (funcs == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB",
					$"Метод класса {instanceGetting.ResultTypeSpec.Type.Name} с именем {name} не существует в данном контексте.", pos);
				return null;
			}

			var funcDesc = _typeAnalyzer.FindSuitableFunction(funcs, args.Select(x => x.ResultTypeSpec),
				instanceGetting.ResultTypeSpec, out argumentsCasts);

			if (funcDesc == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB",
					$"У класса {instanceGetting.ResultTypeSpec.Type.Name} отсутствует перегрузка метода {name} с требуемыми аргументами.", pos);
			}

			return funcDesc;
		}

		public ConstructorDesc? LoadConstructorDescToCall(TypeSpec typeSpec, Expression[] args, out TypeSpec?[] argumentsCasts, PositionInSources pos)
		{
			ConstructorDesc? ctorDesc = null;
			var constructors = _membersFinder.FindConstructors(typeSpec.Type);

			ctorDesc = _typeAnalyzer.FindSuitableConstructor(typeSpec, constructors, args.Select(x => x.ResultTypeSpec), out argumentsCasts);

			if (ctorDesc == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "Constructor with specified arguments could not be found", pos);
			}

			return ctorDesc;
		}

		public TypeDesc GetType(string name)
		{
			return _membersFinder.FindType(name);
		}

		public TypeDesc? LoadType(string typeName, TypeDesc? currentClass, PositionInSources pos)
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

			if (res == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", $"The type '{typeName}' was not found", pos);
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
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "A namespace was not found", pos);
			}
		}

		public VariableDesc? LoadClassField(TypeSpec instanceType, string fieldName, PositionInSources pos)
		{
			if (!instanceType.Type.Variables.TryGetValue(fieldName, out VariableDesc variable))
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "The class field does not exist", pos);
				return null;
			}

			return variable;
		}

		public bool ValidateLocalVariableDeclaration(bool alreadyDeclared, string name, PositionInSources pos)
		{
			if (alreadyDeclared)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "A variable with that name is already declared in this block", pos);
				return false;
			}

			return true;
		}

		public void ReportVariableNotDeclared(string name, PositionInSources pos)
		{
			_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", $"Переменная с именем {name} не объявлена.", pos);
		}

		public void ReportVariableOrFieldNotDeclared(string name, PositionInSources pos)
		{
			_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", $"Переменная или поле с именем {name} не объявлена.", pos);
		}

		public void ReportFieldNotFound(PositionInSources pos)
		{
			_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "No field with that name was found", pos);
		}

		public void ValidateConstructorFieldInitialization(IEnumerable<(string Name, VariableDesc Field, bool IsInit)> fields, PositionInSources pos)
		{
			foreach (var (fieldName, field, isInit) in fields)
			{
				if (field.Declaring.IsRef && !isInit)
				{
					_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB",
						$"Поле '{fieldName}' должно быть инициализировано к выходу из конструктора", pos);
				}
			}
		}

		public void ValidateAllPathsReturnValue(Statement statement, PositionInSources pos)
		{
			if (!statement.InevitableTerminating)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "Не все пути возвращают значение!", pos);
			}
		}

		public bool ValidateReferenceQualifier(Expression expression, TypeSpec targetType)
		{
			if (expression is not DoNotAutoDereferenceIfPointerExpression referenceExpression)
				return true;

			if (!targetType.IsRef)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB",
					"Квалификатор 'refo'/'ref' можно применять только к ссылкам", expression.Pos);
				return false;
			}

			if ((targetType.IsRef && !targetType.IsOwner) && !referenceExpression.IsBorrow)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB",
					"Для заимствованной (ref) ссылки требуется квалификатор 'ref'", expression.Pos);
				return false;
			}

			if ((targetType.IsRef && targetType.IsOwner) && referenceExpression.IsBorrow)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB",
					"Для владеющей (refo) ссылки требуется квалификатор 'refo'", expression.Pos);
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
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "Данный тип не поддерживает инициализатор объекта!", pos);
				return false;
			}

			return true;
		}

		public bool ValidateQualifiedTypeArguments(TypeSpec type, Expression[]? args, PositionInSources pos)
		{
			if (type.QualifiersExists && args != null && args.Length > 0)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB",
					"Если кваллификаторы есть, значит это не прямой вызов конструктора. Нахуя тут аргументы?", pos);
				return false;
			}

			return true;
		}

		public bool ValidateConstructorArguments(Expression[]? args, PositionInSources pos)
		{
			if (args == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "Схуяли аргументы null?", pos);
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
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "Инициализатор объекта поддерживается только массивами!", pos);
				return false;
			}

			if (arrQualifier.Size != (uint)expr.Expressions.Count)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "Недопустимое количество значений в " +
					$"инициализаторе объекта! Размер массива {arrQualifier.Size}, " +
					$"количество объектов {expr.Expressions.Count}", pos);
				return false;
			}

			cellType = arrayType.MakeNoArray();
			needCasts = new bool[expr.Expressions.Count];

			for (int i = 0; i < expr.Expressions.Count; i++)
			{
				Expression childExpr = expr.Expressions[i];
				if (!_typeAnalyzer.CheckTypeMatching(cellType, childExpr.ResultTypeSpec, out bool needCast))
				{
					_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", $"Все типы в данном инициалзиторе " +
						$"объекта должны быть {cellType}, был передан {childExpr.ResultTypeSpec}", pos);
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
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "Попытка обратиться по индексатору к типу не являющемуся массивом.", pos);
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
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "The 'refo' operator can only be applied to a variable or field", pos);
				return false;
			}

			return true;
		}

		public bool ValidateExchangeTarget(Expression target, PositionInSources pos)
		{
			if (!IsLValueTarget(target, true))
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "The '<-' operator can only be applied to a variable or field", pos);
				return false;
			}

			return true;
		}

		public bool ValidateExchangeTypes(TypeSpec target, TypeSpec value, out bool needCast, PositionInSources pos)
		{
			if (!_typeAnalyzer.CheckTypeMatching(target, value, out needCast))
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "Cannot interchange a value of the specified type", pos);
				return false;
			}

			return true;
		}

		public bool ValidateAssignmentTypes(TypeSpec target, TypeSpec value, out bool needCast, PositionInSources pos)
		{
			if (!_typeAnalyzer.CheckTypeMatching(target, value, out needCast))
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "Cannot assign a value of the specified type", pos);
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
					_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "Reassignment of a reference for composite type without qualifier requires an unsafe context", pos);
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
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "Casting array types is prohibited in a safe context", pos);
				return false;
			}

			if (!_typeAnalyzer.SoftCheckTypeMatching(expr.ResultTypeSpec, toType))
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "Implicit casting of heterogeneous types is prohibited in a safe context", pos);
				return false;
			}

			return true;
		}

		public bool ValidateArithmeticOperands(TypeSpec left, TypeSpec right, string operand, PositionInSources pos)
		{
			if (left.Type is FloatTypeDesc || right.Type is FloatTypeDesc)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "Arithmetic operations with floating-point numbers are not supported yet", pos);
				return false;
			}

			if (!_typeAnalyzer.SoftCheckTypeMatching(left, right))
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", $"The operands of the '{operand}' operation must be of matching types", pos);
				return false;
			}

			return true;
		}

		public bool? ClassifyComparison(TypeSpec left, TypeSpec right, PositionInSources pos)
		{
			if (left.Type is FloatTypeDesc || right.Type is FloatTypeDesc)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "Comparison of floating-point numbers is not supported yet", pos);
				return null;
			}

			var uLongType = new TypeSpec(_membersFinder.ULongType);
			var longType = new TypeSpec(_membersFinder.LongType);

			if (_typeAnalyzer.CheckTypeMatching(uLongType, left, out _) && _typeAnalyzer.CheckTypeMatching(uLongType, right, out _))
			{
				return false;
			}

			if (_typeAnalyzer.CheckTypeMatching(longType, left, out _) && _typeAnalyzer.CheckTypeMatching(longType, right, out _))
			{
				return true;
			}

			_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "The compared operands must be of an integer type", pos);
			return null;
		}

		public bool ValidateLogicalAndOperands(TypeSpec left, TypeSpec right, PositionInSources pos)
		{
			var boolType = TypeNameToTypeDesc("bool");
			if (left.Type != boolType || right.Type != boolType)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "The operands of '&&' must be of type bool", pos);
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
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "The operands of the bit operation must be of matching integer types or bool", pos);
				return false;
			}

			return true;
		}

		public bool ValidateBitNotOperand(TypeSpec exprType, PositionInSources pos)
		{
			var boolType = TypeNameToTypeDesc("bool");
			if (exprType.Type != boolType && exprType.Type is not IntegerTypeDesc)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "The '>=' operator requires an integer or bool operand", pos);
				return false;
			}

			return true;
		}

		public bool ValidateStringLiteral(string str, PositionInSources pos)
		{
			if (str[0] != '"' || str[str.Length - 1] != '"')
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "Ivalid string", pos);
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
				_errorsBag.AddError(COMPILATION_LAYER, "REF005",
					"Уточняющими кваллификатороми могут быть только 'own ref', 'refo' или 'ref'.", pos);
				return false;
			}

			if (expr is StubForErrorExpression)
				return false;

			if (!expr.ResultTypeSpec.IsRef)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "REF005",
					"Квалификатор 'refo'/'ref' можно применять только к ссылкам", pos);
				return false;
			}

			return true;
		}

		public void CheckInitializable(Expression? expr, PositionInSources pos)
		{
			if (expr == null) return;
			if (expr is IInitializableExpresion initializable && !initializable.IsInitialized)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "Переменная не инициализирована", pos);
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
			var ulongType = _membersFinder.FindType("ulong");
			return !_typeAnalyzer.CheckTypeMatching(typeSpec, new TypeSpec(ulongType), out _);
		}

		private TypeDesc TypeNameToTypeDesc(string typeName)
		{
			return _membersFinder.FindType(typeName);
		}
	}
}
