using EvolZero.Core.Analysis.Semantic;
using EvolZero.Core.LogicModels;
using EvolZero.Core.LogicModels.Expressions;
using EvolZero.Core.LogicModels.Statements;
using EvolZero.Core.MemebersModels;
using EvolZero.Core.Tools;
using System.Numerics;
using System.Text;

namespace EvolZero.Core.Analysis
{
	public class SemanticTreeBuilder
	{
		private readonly TypeAnalyzer _typeAnalyzer;
		private readonly MembersRefsManager _refsManager;
		private readonly BasicSemanticsValidator _semanticsValidator;

		private Stack<CodeBlock> _blocks = new();
		private readonly Dictionary<TypeDesc, Dictionary<string, ConstValue>> _constFieldValues = new();

		public PositionInSources CurrentPosition { get; set; }

		private class Var(TypeSpec type, bool isInit, bool isConst = false, ConstValue? constValue = null)
		{
			public TypeSpec Type { get; set; } = type;
			public bool IsInit { get; set; } = isInit;
			public bool IsConst { get; set; } = isConst;
			public ConstValue? ConstValue { get; set; } = constValue;
		}

		private class Field(VariableDesc type, bool isInit, bool isConst = false, ConstValue? constValue = null)
		{
			public VariableDesc Type { get; set; } = type;
			public bool IsInit { get; set; } = isInit;
			public bool IsConst { get; set; } = isConst;
			public ConstValue? ConstValue { get; set; } = constValue;
		}


		private class CodeBlock
		{
			// TODO: здесь наверное сделать параметр показывающий текущий тип блока (функция, класс и тп) чтобы понимать можно ли сюда пихать выражение
			public Statement CurentStatement;
			public List<ILogicModel> StatementChilds;
			public Dictionary<string, Var> Variables = new();
			public Dictionary<string, Field>? CurrentClassFields;
			public IFunctionalBlockStatement? CurrentFunction;
			public ClassStatement? CurrentClass;
			public bool IsUnsafe;

			public CodeBlock(Statement curentStatement, List<ILogicModel> statementChilds,
				Dictionary<string, Var> variables, Dictionary<string, Field>? currentClassFields,
				IFunctionalBlockStatement? currentFunction, ClassStatement? currentClass, bool isUnsafe = false)
			{
				CurentStatement = curentStatement;
				CurrentClassFields = currentClassFields;
				StatementChilds = statementChilds;
				Variables = variables;
				CurrentFunction = currentFunction;
				CurrentClass = currentClass;
				IsUnsafe = isUnsafe;
			}
		}

		public SemanticTreeBuilder(TypeAnalyzer typeAnalyzer, MembersRefsManager refsManager, BasicSemanticsValidator semanticsValidator)
		{
			_typeAnalyzer = typeAnalyzer;
			_refsManager = refsManager;
			_semanticsValidator = semanticsValidator;
		}

		public TypeDesc? GetActualType(string typeName)
		{
			var currenClass = _blocks.Peek().CurrentClass?.TypeDesc;
			return _semanticsValidator.LoadType(typeName, currenClass, CurrentPosition);
		}

		public void EnterToNameSpace(string nameSpace)
		{
			_semanticsValidator.AddUsing(nameSpace);
			var childs = new List<ILogicModel>();
			var statement = new NamespaceStatement(nameSpace, childs, CurrentPosition);

			_blocks.Push(new CodeBlock(statement, childs, [], null, null, null));
		}

		public void Using(string nameSpace)
		{
			_semanticsValidator.Using(nameSpace, CurrentPosition);
		}

		public void EnterToClass(string className)
		{
			var typeDesc = _semanticsValidator.GetType(className);
			if (!_constFieldValues.ContainsKey(typeDesc))
				_constFieldValues[typeDesc] = new Dictionary<string, ConstValue>();
			var childs = new List<ILogicModel>();
			var statement = new ClassStatement(typeDesc, childs, CurrentPosition);

			CodeBlock block = _blocks.Peek();
			block.StatementChilds.Add(statement);

			_blocks.Push(new CodeBlock(statement, childs, [], null, null, statement));
		}

		private Dictionary<string, Field> BuildClassFields(ClassStatement currentClass)
		{
			_constFieldValues.TryGetValue(currentClass.TypeDesc, out var cmap);
			return currentClass.TypeDesc.Variables.Values.Select(x =>
			{
				ConstValue? cv = null;
				if (x.IsConst && cmap != null) cmap.TryGetValue(x.Name, out cv);
				return (x.Name, new Field(x, true, x.IsConst, cv));
			}).ToDictionary();
		}

		private void EnterToMethod(CodeBlock block, ClassStatement currentClass, string funcName, List<(TypeSpec Type, string Name)> parameters)
		{
			MethodDesc? methodDesc = _semanticsValidator.LoadMethodDesc(currentClass, funcName, parameters, CurrentPosition);

			if (methodDesc == null)
			{
				var funcStub = new FuncDesc(new TypeSpec(_semanticsValidator.GetType("void")), "", [], false, AccessModifier.Public, []);
				var stubStm = new FunctionStatement(funcStub, [], CurrentPosition);
				_blocks.Push(new CodeBlock(stubStm, [], [], [], stubStm, currentClass));
				return;
			}

			var childs = new List<ILogicModel>();
			var statement = new MethodStatement(methodDesc, childs, CurrentPosition);

			block.StatementChilds.Add(statement);

			var variables = new Dictionary<string, Var>();

			foreach (var param in parameters)
			{
				variables[param.Name] = new(param.Type, true);
			}

			var classFields = BuildClassFields(currentClass);

			_blocks.Push(new CodeBlock(statement, childs, variables, classFields, statement, currentClass));
		}

		private void EnterToSingleFunction(CodeBlock block, string funcName, List<(TypeSpec Type, string Name)> parameters)
		{
			FuncDesc? funcDesc = _semanticsValidator.LoadFuncDesc(funcName, parameters, CurrentPosition);

			if (funcDesc == null)
			{
				var stubStm = new FunctionStatement(null!, [], CurrentPosition);
				_blocks.Push(new CodeBlock(stubStm, [], [], [], stubStm, null));
				return;
			}

			var childs = new List<ILogicModel>();
			var statement = new FunctionStatement(funcDesc, childs, CurrentPosition);

			block.StatementChilds.Add(statement);

			var variables = new Dictionary<string, Var>();

			foreach (var param in parameters)
			{
				variables[param.Name] = new(param.Type, true);
			}

			_blocks.Push(new CodeBlock(statement, childs, variables, null, statement, null));
		}

		public void EnterToFunction(string funcName, List<(TypeSpec Type, string Name)> parameters)
		{
			CodeBlock block = _blocks.Peek();
			var currentClass = block.CurrentClass;

			if (currentClass != null)
			{
				EnterToMethod(block, currentClass, funcName, parameters);
			}
			else
			{
				EnterToSingleFunction(block, funcName, parameters);
			}
		}

		public void EnterToConstructor(List<(TypeSpec Type, string Name)> parameters)
		{
			CodeBlock block = _blocks.Peek();
			var currentClass = block.CurrentClass;

			ConstructorDesc? ctorDesc = _semanticsValidator.LoadConstructorDesc(currentClass, parameters, CurrentPosition);
			if (ctorDesc == null)
			{
				var stubStm = new ConstructorStatement(null!, [], new TypeSpec(_semanticsValidator.GetType("void")), CurrentPosition);
				_blocks.Push(new CodeBlock(stubStm, [], [], [], stubStm, currentClass));
				return;
			}

			var childs = new List<ILogicModel>();
			var statement = new ConstructorStatement(ctorDesc, childs, new TypeSpec(_semanticsValidator.GetType("void")), CurrentPosition);

			block.StatementChilds.Add(statement);

			var variables = new Dictionary<string, Var>();

			foreach (var param in parameters)
			{
				variables[param.Name] = new(param.Type, true);
			}

			Dictionary<string, ConstValue>? cmap = null;
			if (currentClass != null) _constFieldValues.TryGetValue(currentClass.TypeDesc, out cmap);
			var classFields = currentClass?.TypeDesc.Variables.Values.Select(x =>
			{
				ConstValue? cv = null;
				if (x.IsConst && cmap != null) cmap.TryGetValue(x.Name, out cv);
				return (x.Name, new Field(x, x.IsConst, x.IsConst, cv));
			}).ToDictionary();

			_blocks.Push(new CodeBlock(statement, childs, variables, classFields, statement, currentClass));
		}

		public void EnterToDestructor()
		{
			CodeBlock block = _blocks.Peek();
			var currentClass = block.CurrentClass;

			DestructorDesc? dtorDesc = _semanticsValidator.LoadDestructorDesc(currentClass, CurrentPosition);
			if (dtorDesc == null)
			{
				var stubStm = new DestructorStatement(null!, [], new TypeSpec(_semanticsValidator.GetType("void")), CurrentPosition);
				_blocks.Push(new CodeBlock(stubStm, [], [], [], stubStm, currentClass));
				return;
			}

			var childs = new List<ILogicModel>();
			var statement = new DestructorStatement(dtorDesc, childs, new TypeSpec(_semanticsValidator.GetType("void")), CurrentPosition);

			block.StatementChilds.Add(statement);

			var variables = new Dictionary<string, Var>();
			var classFields = currentClass?.TypeDesc.Variables.Values.Select(x => (x.Name, new Field(x, true))).ToDictionary();

			_blocks.Push(new CodeBlock(statement, childs, variables, classFields, statement, currentClass));
		}

		public void EnterToIfBlock(Expression condition)
		{
			var childs = new List<ILogicModel>();
			var statement = new IfStatement(childs, condition, CurrentPosition);

			CodeBlock block = _blocks.Peek();
			block.StatementChilds.Add(statement);

			var currentFunction = block.CurrentFunction;
			if (currentFunction == null) throw new NotImplementedException();
			var currentClass = block.CurrentClass;

			var variables = new Dictionary<string, Var>(block.Variables);
			var classFields = (block.CurrentClassFields != null) ? new Dictionary<string, Field>(block.CurrentClassFields) : null;

			_blocks.Push(new CodeBlock(statement, childs, variables, classFields, currentFunction, currentClass));

			if (CheckStubForError(condition)) return;

			_semanticsValidator.HandleIfStatementArgument(condition, CurrentPosition);
		}

		public void EnterToElseIfBlock(Statement ifStatement, Expression condition)
		{
			var parent = _semanticsValidator.HandleIfElseStatement(ifStatement, condition, CurrentPosition);

			var childs = new List<ILogicModel>();
			var statement = new IfStatement(childs, condition, CurrentPosition);

			CodeBlock block = _blocks.Peek();
			parent?.AddElseIf(statement);

			var currentFunction = block.CurrentFunction;
			if (currentFunction == null) throw new NotImplementedException();

			var currentClass = block.CurrentClass;
			var variables = new Dictionary<string, Var>(block.Variables);
			var classFields = (block.CurrentClassFields != null) ? new Dictionary<string, Field>(block.CurrentClassFields) : null;

			_blocks.Push(new CodeBlock(statement, childs, variables, classFields, currentFunction, currentClass));

			if (CheckStubForError(condition)) return;			
		}

		public void EnterToElseBlock(Statement ifStatement)
		{
			var parent = _semanticsValidator.HandleElseStatement(ifStatement, CurrentPosition);

			var childs = new List<ILogicModel>();
			var statement = new BlockStatement(childs, CurrentPosition);

			CodeBlock block = _blocks.Peek();

			if (parent != null)
				parent.ElseStatement = statement;

			var currentFunction = block.CurrentFunction;
			if (currentFunction == null) throw new NotImplementedException();

			var currentClass = block.CurrentClass;
			var variables = new Dictionary<string, Var>(block.Variables);
			var classFields = (block.CurrentClassFields != null) ? new Dictionary<string, Field>(block.CurrentClassFields) : null;

			_blocks.Push(new CodeBlock(statement, childs, variables, classFields, currentFunction, currentClass));
		}

		public void EnterToWhileBlock(Expression condition)
		{
			var childs = new List<ILogicModel>();
			var statement = new WhileStatement(childs, condition, CurrentPosition);

			CodeBlock block = _blocks.Peek();
			block.StatementChilds.Add(statement);

			var currentFunction = block.CurrentFunction;
			if (currentFunction == null) throw new NotImplementedException();
			var currentClass = block.CurrentClass;

			// TODO: вынести в отдельный метод наверное эти копирования
			var variables = new Dictionary<string, Var>(block.Variables);
			var classFields = (block.CurrentClassFields != null) ? new Dictionary<string, Field>(block.CurrentClassFields) : null;

			_blocks.Push(new CodeBlock(statement, childs, variables, classFields, currentFunction, currentClass));

			if (CheckStubForError(condition)) return;

			_semanticsValidator.HandleWhileStatementArgument(condition, CurrentPosition);
		}

		public void EnterUnsafeBlock()
		{
			var childs = new List<ILogicModel>();
			var statement = new BlockStatement(childs, CurrentPosition, isUnsafe: true);

			CodeBlock block = _blocks.Peek();
			block.StatementChilds.Add(statement);

			var currentFunction = block.CurrentFunction;
			if (currentFunction == null) throw new NotImplementedException();
			var currentClass = block.CurrentClass;

			var variables = new Dictionary<string, Var>(block.Variables);
			var classFields = (block.CurrentClassFields != null) ? new Dictionary<string, Field>(block.CurrentClassFields) : null;

			_blocks.Push(new CodeBlock(statement, childs, variables, classFields, currentFunction, currentClass, true));
		}

		public Statement ExitFromBlock()
		{
			var block = _blocks.Pop();
			Statement statement = block.CurentStatement;

			if (statement is ConstructorStatement && block.CurrentClassFields != null)
			{
				_semanticsValidator.ValidateConstructorFieldInitialization(
					block.CurrentClassFields.Select(x => (x.Key, x.Value.Type, x.Value.IsInit)), CurrentPosition);
			}

			if (statement is IFunctionalBlockStatement fnStatement)
			{
				var voidType = _semanticsValidator.GetType("void");
				if (fnStatement.ReturnType.Type == voidType)
				{
					block.StatementChilds.Add(new ReturnStatement(new SimpleTypeExpression(new TypeSpec(voidType), CurrentPosition), CurrentPosition));
				}
				else
				{
					_semanticsValidator.ValidateAllPathsReturnValue(statement, CurrentPosition);
				}
			}

			return statement;
		}

		public void InserToCurrentBlock(Expression expression)
		{
			_blocks.Peek().StatementChilds.Add(expression);
		}

		public void BuildReturn(Expression returnResult)
		{
			CodeBlock block = _blocks.Peek();
			var currentFunction = block.CurrentFunction;
			if (currentFunction == null) throw new NotImplementedException();

			_semanticsValidator.CheckInitializable(returnResult, CurrentPosition);

			if (!_semanticsValidator.ValidateReferenceQualifier(returnResult, currentFunction.ReturnType))
				return;

			returnResult = AutoDereferenceIfPointer(returnResult, true);
			bool needCast = _semanticsValidator.CheeckNeedCastReturnResult(currentFunction, returnResult, CurrentPosition);

			if (needCast && (returnResult.ResultTypeSpec.Type is IntegerTypeDesc or FloatTypeDesc))
			{
				returnResult = ImplicitIntExtenssion(returnResult, currentFunction.ReturnType);
			}

			_blocks.Peek().StatementChilds.Add(new ReturnStatement(returnResult, CurrentPosition));
		}

		public Expression CallFunction(string name, Expression[] args)
		{
			if (CheckStubForError(args)) return new StubForErrorExpression(CurrentPosition);

			_semanticsValidator.CheckInitializable(args, CurrentPosition);
			var arguments = args.Select(x => AutoDereferenceIfPointer(x, true)).ToArray();

			CodeBlock block = _blocks.Peek();
			FuncDesc? funcDesc = _semanticsValidator.LoadFuncDescToCall(name, arguments, block.CurrentClass, out TypeSpec?[] casts, CurrentPosition);

			if (funcDesc == null)
			{
				var currentClass = block.CurrentClass?.TypeDesc;
				if (currentClass == null)
				{
					return new StubForErrorExpression(CurrentPosition);
				}

				var thisGetting = new AppealToThisExpression(currentClass, CurrentPosition);
				return CallClassMethod(name, thisGetting, args);
			}

			if (!_semanticsValidator.ValidateReferenceQualifiers(arguments, funcDesc.Arguments))
				return new StubForErrorExpression(CurrentPosition);

			for (int i = 0; i < casts.Length; i++)
			{
				TypeSpec? cast = casts[i];
				if (!cast.HasValue || !(arguments[i].ResultTypeSpec.Type is IntegerTypeDesc or FloatTypeDesc)) continue;
				arguments[i] = ImplicitIntExtenssion(arguments[i], cast.Value);
			}

			return new CallFunctionExpression(arguments, funcDesc, CurrentPosition);
		}

		public Expression CallClassMethod(string name, Expression instanceGetting, Expression[] args)
		{
			if (CheckStubForError(args) || CheckStubForError(instanceGetting)) return new StubForErrorExpression(CurrentPosition);

			_semanticsValidator.CheckInitializable(instanceGetting, CurrentPosition);
			_semanticsValidator.CheckInitializable(args, CurrentPosition);

			var arguments = args.Select(x => AutoDereferenceIfPointer(x, true)).ToArray();
			var methodDesc = _semanticsValidator.LoadMethodDescToCall(name, instanceGetting, arguments, out TypeSpec?[] casts, CurrentPosition);

			if (methodDesc == null)
			{
				return new StubForErrorExpression(CurrentPosition);
			}

			if (!_semanticsValidator.ValidateReferenceQualifiers(arguments, methodDesc.Arguments))
				return new StubForErrorExpression(CurrentPosition);

			_refsManager.AddFuncIfGeneric(methodDesc, instanceGetting.ResultTypeSpec);

			Expression[] realArgs = new Expression[arguments.Length];
			var instanceGetter = instanceGetting.ResultTypeSpec.IsRef ?
				instanceGetting : new GetPointerToVarExpression(instanceGetting, false, CurrentPosition);

			for (int i = 0; i < arguments.Length; i++)
			{
				var currentCast = casts[i];
				var currentArg = arguments[i];

				if (currentCast.HasValue && (currentArg.ResultTypeSpec.Type is IntegerTypeDesc))
				{
					realArgs[i] = ImplicitIntExtenssion(currentArg, currentCast.Value);
				}
				else
				{
					realArgs[i] = currentArg;
				}
			}

			return new CallMethodExpression(instanceGetter, realArgs, methodDesc, CurrentPosition);
		}

		public Expression CreateObject(TypeSpec type, Expression[]? args, Expression? objInitializer, bool inHeap)
		{
			_semanticsValidator.CheckInitializable(args, CurrentPosition);

			if (!_semanticsValidator.ValidateObjectInitializerUsage(type, objInitializer, CurrentPosition))
			{
				return new StubForErrorExpression(CurrentPosition);
			}

			if (type.QualifiersExists)
			{
				if (!_semanticsValidator.ValidateQualifiedTypeArguments(type, args, CurrentPosition))
				{
					return new StubForErrorExpression(CurrentPosition);
				}

				Qualifier[] qualifiers = [Qualifier.Owner, Qualifier.Reference, .. type.Qualifiers];
				var resType = new TypeSpec(type.Type, qualifiers, type.ConfiguredGenericParams);

				Expression res = new AllocateHeapMemoryToType(resType, CurrentPosition);

				if (objInitializer != null)
				{
					if (objInitializer is not ObjectInitializerExpression objectInitializer)
						throw new NotImplementedException();

					if (!_semanticsValidator.ValidateObjectInitializer(objectInitializer, type, CurrentPosition, out _, out _))
						return new StubForErrorExpression(CurrentPosition);

					res = objectInitializer.RecreateToObject(res, inHeap);

				}

				return res;
			}

			if (!_semanticsValidator.ValidateConstructorArguments(args, CurrentPosition))
			{
				return new StubForErrorExpression(CurrentPosition);
			}

			if (inHeap)
			{
				return CallHeapConstructor(type, args!);
			}
			else
			{
				var tempVar = CreateTempVar(new TypeSpec(type.Type, [Qualifier.Owner, .. type.Qualifiers], type.ConfiguredGenericParams));
				return CallValueConstructor(type, tempVar, args!);
			}

		}

		private Expression CallHeapConstructor(TypeSpec typeSpec, Expression[] args)
		{
			if (CheckStubForError(args)) return new StubForErrorExpression(CurrentPosition);

			_semanticsValidator.CheckInitializable(args, CurrentPosition);
			var arguments = args.Select(x => AutoDereferenceIfPointer(x, true)).ToArray();

			ConstructorDesc? ctorDesc = _semanticsValidator.LoadConstructorDescToCall(typeSpec, arguments, out TypeSpec?[] casts, CurrentPosition);

			if (ctorDesc == null)
				return new StubForErrorExpression(CurrentPosition);

			if (!_semanticsValidator.ValidateReferenceQualifiers(arguments, ctorDesc.Arguments))
				return new StubForErrorExpression(CurrentPosition);

			_refsManager.AddFuncIfGeneric(ctorDesc, typeSpec);

			for (int i = 0; i < casts.Length; i++)
			{
				TypeSpec? cast = casts[i];
				if (!cast.HasValue || !(arguments[i].ResultTypeSpec.Type is IntegerTypeDesc or FloatTypeDesc)) continue;
				arguments[i] = ImplicitIntExtenssion(arguments[i], cast.Value);
			}

			var memoryType = new TypeSpec(typeSpec.Type, [Qualifier.Owner, Qualifier.Reference], typeSpec.ConfiguredGenericParams);
			var memory = new AllocateHeapMemoryToType(memoryType, pos: CurrentPosition);

			return new CallConstructorExpression(memory, ctorDesc, arguments, true, CurrentPosition);
		}

		private Expression CallValueConstructor(TypeSpec typeSpec, Expression objMemoryGetting, Expression[] args)
		{
			if (CheckStubForError(objMemoryGetting)) return new StubForErrorExpression(CurrentPosition);
			if (CheckStubForError(args)) return new StubForErrorExpression(CurrentPosition);

			_semanticsValidator.CheckInitializable(args, CurrentPosition);
			InitializeVariable(objMemoryGetting);
			var arguments = args.Select(x => AutoDereferenceIfPointer(x, true)).ToArray();

			ConstructorDesc? ctorDesc = _semanticsValidator.LoadConstructorDescToCall(typeSpec, arguments, out TypeSpec?[] casts, CurrentPosition);

			if (ctorDesc != null)
			{
				if (!_semanticsValidator.ValidateReferenceQualifiers(arguments, ctorDesc.Arguments))
					return new StubForErrorExpression(CurrentPosition);

				_refsManager.AddFuncIfGeneric(ctorDesc, typeSpec);

				for (int i = 0; i < casts.Length; i++)
				{
					TypeSpec? cast = casts[i];
					if (!cast.HasValue || !(arguments[i].ResultTypeSpec.Type is IntegerTypeDesc or FloatTypeDesc)) continue;
					arguments[i] = ImplicitIntExtenssion(arguments[i], cast.Value);
				}

				return new CallConstructorExpression(objMemoryGetting, ctorDesc, arguments, false, CurrentPosition);
			}

			return objMemoryGetting;
		}


		public Expression ClassFieldAccess(Expression instanceGetting, string fieldName)
		{
			_semanticsValidator.CheckInitializable(instanceGetting, CurrentPosition);

			VariableDesc? variable = _semanticsValidator.LoadClassField(instanceGetting.ResultTypeSpec, fieldName, CurrentPosition);
			if (variable == null)
			{
				return new StubForErrorExpression(CurrentPosition);
			}

			// Inline const field access
			if (variable.IsConst)
			{
				var owner = instanceGetting.ResultTypeSpec.Type;
				if (_constFieldValues.TryGetValue(owner, out var cmap) && cmap.TryGetValue(fieldName, out var cv))
				{
					var lit = MakeConstLiteral(cv, variable.Declaring);
					if (lit != null) return lit;
				}
			}

			instanceGetting = AutoDereferenceIfPointer(instanceGetting);
			var resultType = _refsManager.FillGeneric(variable.Declaring, instanceGetting.ResultTypeSpec.ConfiguredGenericParams);

			return new StructureFieldAccessExpression(variable, instanceGetting, resultType, true, CurrentPosition);
		}

		public Expression ArrayCellAccess(Expression arrayGetting, Expression indexGetting)
		{
			_semanticsValidator.CheckInitializable(arrayGetting, CurrentPosition);
			_semanticsValidator.CheckInitializable(indexGetting, CurrentPosition);

			// TODO: сделать проверку indexGetting
			arrayGetting = AutoDereferenceIfPointer(arrayGetting);

			if (!_semanticsValidator.ValidateArrayAccess(arrayGetting.ResultTypeSpec, CurrentPosition))
			{
				return new StubForErrorExpression(CurrentPosition);
			}

			return new ArrayCellAccessExpression(arrayGetting, indexGetting, CurrentPosition);
		}

		public Expression GetPointerToVar(Expression variable)
		{
			_semanticsValidator.CheckInitializable(variable, CurrentPosition);

			if (CheckStubForError(variable)) return new StubForErrorExpression(CurrentPosition);

			if (!_semanticsValidator.ValidateRefOperand(variable, CurrentPosition))
			{
				return new StubForErrorExpression(CurrentPosition);
			}

			return new GetPointerToVarExpression(variable, false, CurrentPosition);
		}

		public Expression Exchange(Expression target, Expression value)
		{
			_semanticsValidator.CheckInitializable(target, CurrentPosition);
			_semanticsValidator.CheckInitializable(value, CurrentPosition);

			if (CheckStubForError(target, value)) return new StubForErrorExpression(CurrentPosition);

			var unsafeMode = _blocks.Peek()?.IsUnsafe ?? false;
			bool bothSourcesAreRef = target.ResultTypeSpec.IsRef && value.ResultTypeSpec.IsRef;

			if (value is not DoNotAutoDereferenceIfPointerExpression)
			{
				target = AutoDereferenceIfPointer(target);
			}

			if (target is not DoNotAutoDereferenceIfPointerExpression)
			{
				value = AutoDereferenceIfPointer(value);
			}

			if (!_semanticsValidator.ValidateExchangeTarget(target, CurrentPosition))
			{
				return new StubForErrorExpression(CurrentPosition);
			}

			if (!_semanticsValidator.ValidateReassignment(bothSourcesAreRef, unsafeMode, target, value, CurrentPosition))
			{
				return new StubForErrorExpression(CurrentPosition);
			}

			if (!_semanticsValidator.ValidateExchangeTypes(target.ResultTypeSpec, value.ResultTypeSpec, out bool needCast, CurrentPosition))
			{
				return new StubForErrorExpression(CurrentPosition);
			}

			if (needCast && (value.ResultTypeSpec.Type is IntegerTypeDesc or FloatTypeDesc))
			{
				value = ImplicitIntExtenssion(value, target.ResultTypeSpec);
			}

			var result = new ExchangeExpression(target, value, target.ResultTypeSpec, CurrentPosition);

			if ((target is DoNotAutoDereferenceIfPointerExpression) || (value is DoNotAutoDereferenceIfPointerExpression))
			{
				return new DoNotAutoDereferenceIfPointerExpression(result, CurrentPosition);
			}

			return result;
		}

		public Expression ObjectInitializer(List<Expression> childExpressions)
		{
			for (int i = 0; i < childExpressions.Count; i++)
			{
				childExpressions[i] = AutoDereferenceIfPointer(childExpressions[i], true);
			}

			//небезопасное приведение, ну да похуй. Если будет косяк, пусть лучше здесь отъебнет
			var type = (AnonymousObjectTypeDesc)_semanticsValidator.GetType(AnonymousObjectTypeDesc.TYPE_NAME);
			return new ObjectInitializerExpression(childExpressions, type, CurrentPosition);
		}

		public Expression Division(Expression left, Expression right)
		{
			return ArithmeticOperation(left, right, BinaryOperation.Division, "/");
		}

		public Expression Multiple(Expression left, Expression right)
		{
			return ArithmeticOperation(left, right, BinaryOperation.Multiple, "*");
		}

		public Expression Sum(Expression left, Expression right)
		{
			return ArithmeticOperation(left, right, BinaryOperation.Sum, "+");
		}

		public Expression Sub(Expression left, Expression right)
		{
			return ArithmeticOperation(left, right, BinaryOperation.Sub, "-");
		}

		public Expression ArithmeticOperation(Expression left, Expression right, BinaryOperation operation, string operand)
		{
			_semanticsValidator.CheckInitializable(left, CurrentPosition);
			_semanticsValidator.CheckInitializable(right, CurrentPosition);

			if (CheckStubForError(left, right)) return new StubForErrorExpression(CurrentPosition);

			var leftAccessor = AutoDereferenceIfPointer(left);
			var rightAccessor = AutoDereferenceIfPointer(right);

			// const folding (supports int and double compile-time evaluation)
			if (TryFoldArithmeticConst(leftAccessor, rightAccessor, operation, out var folded))
			{
				return folded!;
			}

			if (!_semanticsValidator.ValidateArithmeticOperands(leftAccessor.ResultTypeSpec, rightAccessor.ResultTypeSpec, operand, CurrentPosition))
			{
				return new StubForErrorExpression(CurrentPosition);
			}

			var resultType = GetWiderType(leftAccessor.ResultTypeSpec, rightAccessor.ResultTypeSpec);
			leftAccessor = ImplicitIntExtenssion(leftAccessor, resultType);
			rightAccessor = ImplicitIntExtenssion(rightAccessor, resultType);

			return new SimpleBinaryOperationExpression(operation, leftAccessor, rightAccessor, resultType, CurrentPosition);
		}

		private bool TryFoldArithmeticConst(Expression left, Expression right, BinaryOperation operation, out Expression? folded)
		{
			folded = null;
			if (!TryEvaluateConst(left, out var l) || !TryEvaluateConst(right, out var r))
				return false;

			if (l.ValueKind == ConstValue.Kind.Int && r.ValueKind == ConstValue.Kind.Int)
			{
				BigInteger res;
				switch (operation)
				{
					case BinaryOperation.Sum: res = l.Int + r.Int; break;
					case BinaryOperation.Sub: res = l.Int - r.Int; break;
					case BinaryOperation.Multiple: res = l.Int * r.Int; break;
					case BinaryOperation.Division:
						if (r.Int == 0) return false;
						res = l.Int / r.Int; break;
					default: return false;
				}
				var resultType = GetWiderType(left.ResultTypeSpec, right.ResultTypeSpec);
				if (resultType.Type is FloatTypeDesc)
				{
					folded = new DoubleConstExpression(resultType, (double)res, CurrentPosition);
				}
				else
				{
					folded = new NumConstExpression(resultType, GetBaseType(resultType), res, CurrentPosition);
				}
				return true;
			}

			if ((l.ValueKind == ConstValue.Kind.Double || l.ValueKind == ConstValue.Kind.Int) &&
				(r.ValueKind == ConstValue.Kind.Double || r.ValueKind == ConstValue.Kind.Int))
			{
				double ld = l.ValueKind == ConstValue.Kind.Double ? l.Double : (double)l.Int;
				double rd = r.ValueKind == ConstValue.Kind.Double ? r.Double : (double)r.Int;
				double res;
				switch (operation)
				{
					case BinaryOperation.Sum: res = ld + rd; break;
					case BinaryOperation.Sub: res = ld - rd; break;
					case BinaryOperation.Multiple: res = ld * rd; break;
					case BinaryOperation.Division: res = ld / rd; break;
					default: return false;
				}
				var doubleType = new TypeSpec(_semanticsValidator.GetType("double"));
				folded = new DoubleConstExpression(doubleType, res, CurrentPosition);
				return true;
			}

			return false;
		}

		public Expression Compare(Expression left, Expression right, CompareOperator compareOperator)
		{
			_semanticsValidator.CheckInitializable(left, CurrentPosition);
			_semanticsValidator.CheckInitializable(right, CurrentPosition);

			if (CheckStubForError(left, right)) return new StubForErrorExpression(CurrentPosition);

			var leftAccessor = AutoDereferenceIfPointer(left);
			var rightAccessor = AutoDereferenceIfPointer(right);

			var boolTypeSpec = new TypeSpec(_semanticsValidator.GetType("bool"));

			bool? isSigned = _semanticsValidator.ClassifyComparison(
				leftAccessor.ResultTypeSpec, rightAccessor.ResultTypeSpec, CurrentPosition);

			if (isSigned == null)
			{
				return new StubForErrorExpression(CurrentPosition);
			}

			return new CompareOperationExpression(compareOperator, isSigned.Value, leftAccessor, rightAccessor, boolTypeSpec, CurrentPosition);
		}

		public Expression LogicalAnd(Expression left, Expression right)
		{
			_semanticsValidator.CheckInitializable(left, CurrentPosition);
			_semanticsValidator.CheckInitializable(right, CurrentPosition);

			if (CheckStubForError(left, right)) return new StubForErrorExpression(CurrentPosition);

			if (!_semanticsValidator.ValidateLogicalAndOperands(left.ResultTypeSpec, right.ResultTypeSpec, CurrentPosition))
			{
				return new StubForErrorExpression(CurrentPosition);
			}

			var boolType = _semanticsValidator.GetType("bool");

			var leftAccessor = AutoDereferenceIfPointer(left);
			var rightAccessor = AutoDereferenceIfPointer(right);

			return new SimpleBinaryOperationExpression(BinaryOperation.LogicalAnd, leftAccessor, rightAccessor, new TypeSpec(boolType), CurrentPosition);
		}

		//public Expr LogicalOr(Expr left, Expr right)
		//{
		//	var boolType = _membersFinder.FindType("bool");
		//	if (left.Declaring.Type != boolType || right.Declaring.Type != boolType)
		//		throw new NotImplementedException();

		//	var leftAccessor = AutoDereferenceIfPointer(left);
		//	var rightAccessor = AutoDereferenceIfPointer(right);

		//	throw new NotImplementedException();
		//}

		private Expression BitOperationPrepeare(BinaryOperation operation, Expression left, Expression right)
		{
			_semanticsValidator.CheckInitializable(left, CurrentPosition);
			_semanticsValidator.CheckInitializable(right, CurrentPosition);

			if (CheckStubForError(left, right)) return new StubForErrorExpression(CurrentPosition);

			if (!_semanticsValidator.ValidateBitOperationOperands(left.ResultTypeSpec, right.ResultTypeSpec, CurrentPosition))
			{
				return new StubForErrorExpression(CurrentPosition);
			}

			var leftExpr = AutoDereferenceIfPointer(left);
			var rightExpr = AutoDereferenceIfPointer(right);

			return new SimpleBinaryOperationExpression(operation, leftExpr, rightExpr, new TypeSpec(left.ResultTypeSpec.Type), CurrentPosition);
		}

		public Expression BitAnd(Expression leftExpr, Expression rightExpr)
		{
			return BitOperationPrepeare(BinaryOperation.BitAnd, leftExpr, rightExpr);
		}

		public Expression BitXor(Expression leftExpr, Expression rightExpr)
		{
			return BitOperationPrepeare(BinaryOperation.BitXor, leftExpr, rightExpr);
		}

		public Expression BitOr(Expression leftExpr, Expression rightExpr)
		{
			return BitOperationPrepeare(BinaryOperation.BitOr, leftExpr, rightExpr);
		}

		public Expression BitNot(Expression expr)
		{
			_semanticsValidator.CheckInitializable(expr, CurrentPosition);

			if (CheckStubForError(expr)) return new StubForErrorExpression(CurrentPosition);

			if (!_semanticsValidator.ValidateBitNotOperand(expr.ResultTypeSpec, CurrentPosition))
			{
				return new StubForErrorExpression(CurrentPosition);
			}

			var accessor = AutoDereferenceIfPointer(expr);

			return new NotExpression(accessor, CurrentPosition);
		}

		public Expression CreateInt(BigInteger num)
		{
			return new NumConstExpression(new TypeSpec(_semanticsValidator.IntType), BaseTypes.Int, num, CurrentPosition);
		}

		public Expression CreateDouble(double num)
		{
			return new DoubleConstExpression(new TypeSpec(_semanticsValidator.GetType("double")), num, CurrentPosition);
		}

		public Expression CreateBool(bool value)
		{
			return new BoolConstExpression(new TypeSpec(_semanticsValidator.GetType("bool")), value, CurrentPosition);
		}

		public Expression CreateShort(BigInteger num)
		{
			return new NumConstExpression(new TypeSpec(_semanticsValidator.GetType("short")), BaseTypes.Short, num, CurrentPosition);
		}

		public Expression CreateByte(BigInteger num)
		{
			return new NumConstExpression(new TypeSpec(_semanticsValidator.GetType("byte")), BaseTypes.Byte, num, CurrentPosition);
		}

		public Expression CreateString(string str)
		{
			if (!_semanticsValidator.ValidateStringLiteral(str, CurrentPosition))
			{
				return new StubForErrorExpression(CurrentPosition);
			}

			byte[] strBytes = Encoding.UTF8.GetBytes($"{str.Replace(@"\n", Environment.NewLine)[1..^1]}\0");
			return new GlobalArrayExpression(strBytes, new TypeSpec(_semanticsValidator.GetType("byte"),
				[Qualifier.Reference, new ArrayQualifier((ulong)strBytes.LongLength)]), CurrentPosition);
		}

		public Expression CreateLocalVariable(string name, TypeSpec declaring)
		{
			CodeBlock block = _blocks.Peek();
			if (!_semanticsValidator.ValidateLocalVariableDeclaration(block.Variables.ContainsKey(name), name, CurrentPosition))
			{
				return new StubForErrorExpression(CurrentPosition);
			}

			Expression res = new VariableCreatingExpression(name, declaring, false, CurrentPosition);
			block.Variables[name] = new(declaring, !declaring.IsRef && declaring.Type.IsBaseType, false, null);

			if (declaring.IsRef)
			{
				res = new DoNotAutoDereferenceIfPointerExpression(res, !declaring.IsOwner, res.Pos);
			}

			_refsManager.AddTypeIfGeneric(declaring);

			return res;
		}

		public bool ValidateConstType(TypeSpec declaring, PositionInSources pos)
		{
			return _semanticsValidator.ValidateConstType(declaring, pos);
		}

		public void ReportConstRequiresInitializer(PositionInSources pos)
		{
			_semanticsValidator.ReportConstMissingInitializer(pos);
		}

		public void RegisterConstLocal(string name, TypeSpec declaring, ConstValue value, PositionInSources pos)
		{
			CodeBlock block = _blocks.Peek();
			if (!_semanticsValidator.ValidateLocalVariableDeclaration(block.Variables.ContainsKey(name), name, pos))
			{
				return;
			}
			block.Variables[name] = new(declaring, true, true, value);
		}

		public Expression? MakeConstLiteral(ConstValue value, TypeSpec targetType)
		{
			switch (value.ValueKind)
			{
				case ConstValue.Kind.Bool:
					if (targetType.Type.Name != "bool") return null;
					return new BoolConstExpression(new TypeSpec(_semanticsValidator.GetType("bool")), value.Bool, CurrentPosition);
				case ConstValue.Kind.Double:
					if (targetType.Type is not FloatTypeDesc) return null;
					return new DoubleConstExpression(targetType, value.Double, CurrentPosition);
				case ConstValue.Kind.Int:
					if (targetType.Type is IntegerTypeDesc)
						return new NumConstExpression(targetType, GetBaseType(targetType), value.Int, CurrentPosition);
					if (targetType.Type is FloatTypeDesc)
						return new DoubleConstExpression(targetType, (double)value.Int, CurrentPosition);
					return null;
				default:
					return null;
			}
		}

		private BaseTypes GetBaseType(TypeSpec type)
		{
			return type.Type.Name switch
			{
				"byte" => BaseTypes.Byte,
				"short" => BaseTypes.Short,
				"int" => BaseTypes.Int,
				"long" => BaseTypes.Long,
				"ulong" => BaseTypes.ULong,
				"uint" => BaseTypes.UInt,
				"ushort" => BaseTypes.UShort,
				"sbyte" => BaseTypes.SByte,
				_ => BaseTypes.Int
			};
		}

		public bool TryEvaluateConstExpression(Expression expr, TypeSpec targetType, out ConstValue? value, PositionInSources pos)
		{
			value = null;
			if (expr is StubForErrorExpression) return false;
			if (!TryEvaluateConst(expr, out var eval))
			{
				_semanticsValidator.ReportConstInitializerNotCompileTime(pos);
				return false;
			}

			var literal = MakeConstLiteralForTarget(eval, targetType);
			if (literal == null)
			{
				_semanticsValidator.ReportConstTypeMismatch(pos);
				return false;
			}

			value = eval.ValueKind == ConstValue.Kind.Int && targetType.Type is FloatTypeDesc
				? ConstValue.FromDouble((double)eval.Int)
				: (eval.ValueKind == ConstValue.Kind.Int ? ConstValue.FromInt(eval.Int) : (eval.ValueKind == ConstValue.Kind.Double ? ConstValue.FromDouble(eval.Double) : ConstValue.FromBool(eval.Bool)));
			return true;
		}

		private ConstValue? MakeConstLiteralForTarget(ConstValue eval, TypeSpec targetType)
		{
			switch (eval.ValueKind)
			{
				case ConstValue.Kind.Bool:
					return targetType.Type.Name == "bool" ? eval : null;
				case ConstValue.Kind.Double:
					if (targetType.Type is FloatTypeDesc) return eval;
					return null;
				case ConstValue.Kind.Int:
					if (targetType.Type is IntegerTypeDesc) return eval;
					if (targetType.Type is FloatTypeDesc) return ConstValue.FromDouble((double)eval.Int);
					return null;
				default:
					return null;
			}
		}

		public bool TryEvaluateArraySize(Expression expr, out ulong size, PositionInSources pos)
		{
			size = 0;
			var evaluatedAsInt = TryEvaluateConst(expr, out var eval) && eval.ValueKind == ConstValue.Kind.Int;
			var isNegative = evaluatedAsInt && eval.Int < 0;
			if (!_semanticsValidator.ValidateConstArraySize(evaluatedAsInt, isNegative, pos))
				return false;
			size = (ulong)eval.Int;
			return true;
		}

		private bool TryEvaluateConst(Expression expr, out ConstValue value)
		{
			value = ConstValue.FromInt(0);
			expr = UnwrapConstExpr(expr);

			if (expr is NumConstExpression num)
			{
				value = ConstValue.FromInt(num.Value);
				return true;
			}
			if (expr is DoubleConstExpression dbl)
			{
				value = ConstValue.FromDouble(dbl.Value);
				return true;
			}
			if (expr is BoolConstExpression b)
			{
				value = ConstValue.FromBool(b.Value);
				return true;
			}
			if (expr is VariableAccessExpression varAccess)
			{
				var v = ResolveConstVar(varAccess.Name);
				if (v == null) return false;
				value = v;
				return true;
			}
			if (expr is StructureFieldAccessExpression fieldAccess)
			{
				var f = ResolveConstField(fieldAccess);
				if (f == null) return false;
				value = f;
				return true;
			}
			if (expr is IntToIntExtensionExpression intExt)
			{
				if (!TryEvaluateConst(intExt.NumGetting, out var inner) || inner.ValueKind != ConstValue.Kind.Int) return false;
				value = ConstValue.FromInt(inner.Int);
				return true;
			}
			if (expr is IntTruncExpression trunc)
			{
				if (!TryEvaluateConst(trunc.NumGetting, out var inner) || inner.ValueKind != ConstValue.Kind.Int) return false;
				value = ConstValue.FromInt(inner.Int);
				return true;
			}
			if (expr is IntToFloatExtensionExpression i2f)
			{
				if (!TryEvaluateConst(i2f.NumGetting, out var inner) || inner.ValueKind != ConstValue.Kind.Int) return false;
				value = ConstValue.FromDouble((double)inner.Int);
				return true;
			}
			if (expr is FloatToIntExpression f2i)
			{
				if (!TryEvaluateConst(f2i.NumGetting, out var inner) || inner.ValueKind != ConstValue.Kind.Double) return false;
				value = ConstValue.FromInt((BigInteger)inner.Double);
				return true;
			}
			if (expr is FloatToFloatExpression f2f)
			{
				if (!TryEvaluateConst(f2f.NumGetting, out var inner) || inner.ValueKind != ConstValue.Kind.Double) return false;
				value = inner;
				return true;
			}
			if (expr is CastExpression cast)
			{
				return TryEvaluateConst(cast.Expression, out value);
			}
			if (expr is SimpleBinaryOperationExpression bin)
			{
				return TryEvaluateBinary(bin, out value);
			}
			if (expr is CompareOperationExpression cmp)
			{
				return TryEvaluateCompare(cmp, out value);
			}
			if (expr is NotExpression notExpr)
			{
				if (!TryEvaluateConst(notExpr.Expression, out var inner)) return false;
				if (inner.ValueKind == ConstValue.Kind.Bool) { value = ConstValue.FromBool(!inner.Bool); return true; }
				if (inner.ValueKind == ConstValue.Kind.Int) { value = ConstValue.FromInt(~inner.Int); return true; }
				return false;
			}

			return false;
		}

		private bool TryEvaluateBinary(SimpleBinaryOperationExpression bin, out ConstValue value)
		{
			value = ConstValue.FromInt(0);
			if (!TryEvaluateConst(bin.LeftExpression, out var l) || !TryEvaluateConst(bin.RightExpression, out var r))
				return false;

			if (l.ValueKind == ConstValue.Kind.Int && r.ValueKind == ConstValue.Kind.Int)
			{
				switch (bin.OperationType)
				{
					case BinaryOperation.Sum: value = ConstValue.FromInt(l.Int + r.Int); return true;
					case BinaryOperation.Sub: value = ConstValue.FromInt(l.Int - r.Int); return true;
					case BinaryOperation.Multiple: value = ConstValue.FromInt(l.Int * r.Int); return true;
					case BinaryOperation.Division: if (r.Int == 0) return false; value = ConstValue.FromInt(l.Int / r.Int); return true;
					case BinaryOperation.BitAnd: value = ConstValue.FromInt(l.Int & r.Int); return true;
					case BinaryOperation.BitOr: value = ConstValue.FromInt(l.Int | r.Int); return true;
					case BinaryOperation.BitXor: value = ConstValue.FromInt(l.Int ^ r.Int); return true;
					default: return false;
				}
			}

			if ((l.ValueKind == ConstValue.Kind.Double || l.ValueKind == ConstValue.Kind.Int) && (r.ValueKind == ConstValue.Kind.Double || r.ValueKind == ConstValue.Kind.Int))
			{
				double ld = l.ValueKind == ConstValue.Kind.Double ? l.Double : (double)l.Int;
				double rd = r.ValueKind == ConstValue.Kind.Double ? r.Double : (double)r.Int;
				switch (bin.OperationType)
				{
					case BinaryOperation.Sum: value = ConstValue.FromDouble(ld + rd); return true;
					case BinaryOperation.Sub: value = ConstValue.FromDouble(ld - rd); return true;
					case BinaryOperation.Multiple: value = ConstValue.FromDouble(ld * rd); return true;
					case BinaryOperation.Division: value = ConstValue.FromDouble(ld / rd); return true;
					default: return false;
				}
			}

			if (l.ValueKind == ConstValue.Kind.Bool && r.ValueKind == ConstValue.Kind.Bool)
			{
				switch (bin.OperationType)
				{
					case BinaryOperation.LogicalAnd: value = ConstValue.FromBool(l.Bool && r.Bool); return true;
					case BinaryOperation.BitAnd: value = ConstValue.FromBool(l.Bool && r.Bool); return true;
					case BinaryOperation.BitOr: value = ConstValue.FromBool(l.Bool || r.Bool); return true;
					case BinaryOperation.BitXor: value = ConstValue.FromBool(l.Bool ^ r.Bool); return true;
					default: return false;
				}
			}

			return false;
		}

		private bool TryEvaluateCompare(CompareOperationExpression cmp, out ConstValue value)
		{
			value = ConstValue.FromBool(false);
			if (!TryEvaluateConst(cmp.LeftExpression, out var l) || !TryEvaluateConst(cmp.RightExpression, out var r))
				return false;
			if (l.ValueKind != ConstValue.Kind.Int || r.ValueKind != ConstValue.Kind.Int)
			{
				// bool/float comparisons not supported in existing compare - keep false
				return false;
			}
			int c = l.Int.CompareTo(r.Int);
			bool res = cmp.CompareOperator switch
			{
				CompareOperator.Equal => c == 0,
				CompareOperator.NotEqual => c != 0,
				CompareOperator.LessThan => c < 0,
				CompareOperator.GreaterThan => c > 0,
				_ => false
			};
			value = ConstValue.FromBool(res);
			return true;
		}

		private ConstValue? ResolveConstVar(string name)
		{
			foreach (var block in _blocks)
			{
				if (block.Variables.TryGetValue(name, out var v) && v.IsConst)
					return v.ConstValue;
			}
			return null;
		}

		private ConstValue? ResolveConstField(StructureFieldAccessExpression fieldAccess)
		{
			// only this.field (const field) - allow when target is this/current class
			var block = _blocks.Peek();
			if (block.CurrentClassFields != null && block.CurrentClassFields.TryGetValue(fieldAccess.Field.Name, out var f) && f.IsConst)
				return f.ConstValue;
			return null;
		}

		private static bool IsConstLiteral(Expression expr) =>
			UnwrapConstExpr(expr) is NumConstExpression or DoubleConstExpression or BoolConstExpression;

		private static Expression UnwrapConstExpr(Expression expr)
		{
			while (true)
			{
				if (expr is DoNotAutoDereferenceIfPointerExpression d) { expr = d.Expression; continue; }
				if (expr is PointerDereferenceExpression p) { expr = p.Target; continue; }
				return expr;
			}
		}

		private void InitializeVariable(Expression expr)
		{
			if (expr is DoNotAutoDereferenceIfPointerExpression xyeta)
			{
				expr = xyeta.Expression;
			}

			if (expr is PointerDereferenceExpression ebanina)
			{
				expr = ebanina.Target;
			}

			if (expr is not IInitializableExpresion initializable || initializable.IsInitialized)
				return;

			if (expr is StructureFieldAccessExpression field)
			{
				_blocks.Peek().CurrentClassFields![field.Field.Name].IsInit = true;
			}
			else if (expr is VariableAccessExpression varAccess)
			{
				_blocks.Peek().Variables[varAccess.Name].IsInit = true;
			}
			else if (expr is VariableCreatingExpression varCreate)
			{
				_blocks.Peek().Variables[varCreate.Name].IsInit = true;
			}
		}

		public Expression VariableAssing(Expression varExpr, Expression expr)
		{
			_semanticsValidator.CheckInitializable(expr, CurrentPosition);
			if (CheckStubForError(varExpr, expr)) return new StubForErrorExpression(CurrentPosition);

			// const assignment check
			if (IsConstLiteral(varExpr))
			{
				_semanticsValidator.ValidateConstAssignmentTarget(true, false, CurrentPosition);
				return new StubForErrorExpression(CurrentPosition);
			}
			if (varExpr is VariableAccessExpression va)
			{
				var block0 = _blocks.Peek();
				if (block0.Variables.TryGetValue(va.Name, out var vmeta) && !_semanticsValidator.ValidateConstAssignmentTarget(vmeta.IsConst, false, CurrentPosition))
				{
					return new StubForErrorExpression(CurrentPosition);
				}
			}

			InitializeVariable(varExpr);

			var unsafeMode = _blocks.Peek()?.IsUnsafe ?? false;
			bool bothSourcesAreRef = varExpr.ResultTypeSpec.IsRef && expr.ResultTypeSpec.IsRef;

			if (expr is not DoNotAutoDereferenceIfPointerExpression)
			{
				varExpr = AutoDereferenceIfPointer(varExpr);
			}

			if (varExpr is not DoNotAutoDereferenceIfPointerExpression)
			{
				expr = AutoDereferenceIfPointer(expr);
			}

			if (!_semanticsValidator.ValidateAssignmentTypes(varExpr.ResultTypeSpec, expr.ResultTypeSpec, out bool needCast, CurrentPosition))
			{
				return new StubForErrorExpression(CurrentPosition);
			}

			if (!_semanticsValidator.ValidateReassignment(bothSourcesAreRef, unsafeMode, varExpr, expr, CurrentPosition))
			{
				return new StubForErrorExpression(CurrentPosition);
			}

			if (needCast && (expr.ResultTypeSpec.Type is IntegerTypeDesc or FloatTypeDesc))
			{
				expr = ImplicitIntExtenssion(expr, varExpr.ResultTypeSpec);
			}

			return new SimpleBinaryOperationExpression(BinaryOperation.Assing, varExpr, expr, varExpr.ResultTypeSpec, CurrentPosition);
		}

		public Expression VariableAccess(string name)
		{
			CodeBlock block = _blocks.Peek();
			if (!block.Variables.TryGetValue(name, out var value))
			{
				var currentClass = block.CurrentClass?.TypeDesc;
				if (currentClass == null)
				{
					_semanticsValidator.ReportVariableNotDeclared(name, CurrentPosition);
					return new StubForErrorExpression(CurrentPosition);
				}

				if (block.CurrentClassFields != null && block.CurrentClassFields.TryGetValue(name, out var field))
				{
					if (field.IsConst && field.ConstValue != null)
					{
						var lit = MakeConstLiteral(field.ConstValue, field.Type.Declaring);
						if (lit != null) return lit;
					}

					TypeSpec fieldDeclaring = field.Type.Declaring;

					Expression thisGetting = new AppealToThisExpression(currentClass, CurrentPosition);
					thisGetting = new PointerDereferenceExpression(thisGetting, CurrentPosition);

					return new StructureFieldAccessExpression(field.Type, thisGetting, fieldDeclaring, field.IsInit, CurrentPosition);
				}

				// field access from class-level context (no CurrentClassFields map yet)
				if (currentClass.Variables.TryGetValue(name, out var fieldDesc))
				{
					if (fieldDesc.IsConst && _constFieldValues.TryGetValue(currentClass, out var cmap) && cmap.TryGetValue(name, out var cv))
					{
						var lit = MakeConstLiteral(cv, fieldDesc.Declaring);
						if (lit != null) return lit;
					}

					TypeSpec fieldDeclaring = fieldDesc.Declaring;
					Expression thisGetting = new AppealToThisExpression(currentClass, CurrentPosition);
					thisGetting = new PointerDereferenceExpression(thisGetting, CurrentPosition);
					return new StructureFieldAccessExpression(fieldDesc, thisGetting, fieldDeclaring, false, CurrentPosition);
				}

				_semanticsValidator.ReportVariableOrFieldNotDeclared(name, CurrentPosition);
				return new StubForErrorExpression(CurrentPosition);
			}

			if (value.IsConst && value.ConstValue != null)
			{
				var lit = MakeConstLiteral(value.ConstValue, value.Type);
				if (lit != null) return lit;
			}

			_refsManager.AddTypeIfGeneric(value.Type);

			return new VariableAccessExpression(name, value.Type, value.IsInit, CurrentPosition);
		}

		public bool CurrentClassHasRefFields()
		{
			var currentClass = _blocks.Peek().CurrentClass?.TypeDesc;
			if (currentClass == null) return false;

			return currentClass.Variables.Values.Any(v => v.Declaring.IsRef);
		}

		public bool TryEvaluateConstInitializer(Expression value, TypeSpec targetType, out ConstValue? constValue)
		{
			constValue = null;
			return TryEvaluateConstExpression(value, targetType, out constValue, CurrentPosition);
		}

		public void RegisterConstField(string fieldName, TypeSpec type, ConstValue value)
		{
			var cls = _blocks.Peek().CurrentClass?.TypeDesc;
			if (cls == null) return;
			if (!_constFieldValues.ContainsKey(cls)) _constFieldValues[cls] = new Dictionary<string, ConstValue>();
			_constFieldValues[cls][fieldName] = value;
		}

		public Expression FieldAssing(string fieldName, Expression value)
		{
			_semanticsValidator.CheckInitializable(value, CurrentPosition);

			CodeBlock block = _blocks.Peek();
			var currentClass = block.CurrentClass?.TypeDesc;
			if (currentClass == null || block.CurrentClassFields == null || !block.CurrentClassFields.TryGetValue(fieldName, out var field))
			{
				_semanticsValidator.ReportFieldNotFound(CurrentPosition);
				return new StubForErrorExpression(CurrentPosition);
			}

			if (!_semanticsValidator.ValidateConstAssignmentTarget(field.IsConst, true, CurrentPosition))
			{
				return new StubForErrorExpression(CurrentPosition);
			}

			TypeSpec fieldDeclaring = field.Type.Declaring;

			Expression thisGetting = new AppealToThisExpression(currentClass, CurrentPosition);
			thisGetting = new PointerDereferenceExpression(thisGetting, CurrentPosition);
			Expression fieldAccess = new StructureFieldAccessExpression(field.Type, thisGetting, fieldDeclaring, field.IsInit, CurrentPosition);

			if (fieldDeclaring.IsRef)
			{
				fieldAccess = new DoNotAutoDereferenceIfPointerExpression(fieldAccess, fieldAccess.Pos);
			}

			return VariableAssing(fieldAccess, value);
		}

		public Expression SetQualifier(Expression expr, Qualifier[] qualifier)
		{
			if (!_semanticsValidator.ValidateQualifier(expr, qualifier, out bool isBorrowRef, CurrentPosition))
			{
				return new StubForErrorExpression(CurrentPosition);
			}

			return new DoNotAutoDereferenceIfPointerExpression(expr, isBorrowRef, CurrentPosition);
		}

		public Expression TypeCast(Expression expr, TypeSpec toType)
		{
			_semanticsValidator.CheckInitializable(expr, CurrentPosition);
			if (CheckStubForError(expr)) return new StubForErrorExpression(CurrentPosition);

			var unsafeMode = _blocks.Peek()?.IsUnsafe ?? false;

			if (!_semanticsValidator.ValidateCast(expr, toType, unsafeMode, CurrentPosition))
			{
				return new StubForErrorExpression(CurrentPosition);
			}

			return BuildCastExpression(expr, toType);
		}

		private Expression BuildCastExpression(Expression expr, TypeSpec toType)
		{
			TypeSpec fromSpec = expr.ResultTypeSpec;

			bool fromIsPointer = fromSpec.IsRef;
			bool toIsPointer = toType.IsRef;
			bool fromIsInt = fromSpec.Type is IntegerTypeDesc;
			bool toIsInt = toType.Type is IntegerTypeDesc;
			bool fromIsFloat = fromSpec.Type is FloatTypeDesc;
			bool toIsFloat = toType.Type is FloatTypeDesc;

			if (fromIsPointer && toIsPointer)
				return new CastExpression(expr, toType, CurrentPosition);

			if (fromIsInt && toIsPointer)
				return new IntToPointerExpression(expr, toType, CurrentPosition);

			if (fromIsPointer && toIsInt)
				return new PointerToIntExpression(expr, toType, CurrentPosition);

			if (fromIsInt && toIsFloat)
				return new IntToFloatExtensionExpression(expr, _semanticsValidator.IsSignedInteger(fromSpec), toType, CurrentPosition);

			if (fromIsFloat && toIsInt)
				return new FloatToIntExpression(expr, _semanticsValidator.IsSignedInteger(toType), toType, CurrentPosition);

			if (fromIsInt && toIsInt)
			{
				if (fromSpec.Type == toType.Type)
					return new CastExpression(expr, toType, CurrentPosition); // TODO: тут должно быть сообщение что приведение бессмыслено

				if (_typeAnalyzer.CheckTypeMatching(toType, fromSpec, out _))
					return new IntToIntExtensionExpression(expr, _semanticsValidator.IsSignedInteger(fromSpec), toType, CurrentPosition);

				if (_typeAnalyzer.CheckTypeMatching(fromSpec, toType, out _))
					return new IntTruncExpression(expr, toType, CurrentPosition);

			}

			if (fromIsFloat && toIsFloat)
			{
				if (fromSpec.Type == toType.Type)
					return new CastExpression(expr, toType, CurrentPosition);

				if (_typeAnalyzer.CheckTypeMatching(toType, fromSpec, out _))
					return new FloatToFloatExpression(expr, toType, CurrentPosition);

				if (_typeAnalyzer.CheckTypeMatching(fromSpec, toType, out _))
					return new FloatTruncExpression(expr, toType, CurrentPosition);
			}

			return new ReinterpretCastExpression(expr, toType, CurrentPosition);
		}

		/// <summary>
		/// Создает <see cref="Expression"/> для каста целого числа к переданному <see cref="TypeDesc"/>.
		/// Подразумивается что <paramref name="expr"/> является целым числом, то есть может быть раширен до long, а
		/// <paramref name="resultType"/> либо целоче число, либо число с плвающей точкой.
		/// </summary>
		/// <param name="expr">Выражение, которое нужно привести к типу <paramref name="resultType"/>. 
		/// Должно иметь тип либо целого числа, либо числа с плавающей точкой</param>
		/// <param name="resultType"></param>
		/// <returns></returns>
		private Expression ImplicitIntExtenssion(Expression expr, TypeSpec resultType)
		{
			_semanticsValidator.CheckInitializable(expr, CurrentPosition);
			if (expr.ResultTypeSpec.Type == resultType.Type) return expr;

			var doubleType = _semanticsValidator.GetType("double");

			if (expr.ResultTypeSpec.Type is FloatTypeDesc && resultType.Type is FloatTypeDesc)
			{
				return new FloatToFloatExpression(expr, resultType, CurrentPosition);
			}

			bool isSigned = _semanticsValidator.IsSignedInteger(expr.ResultTypeSpec);
			bool resultTypeIsFloat = _typeAnalyzer.CheckTypeMatching(resultType, new TypeSpec(doubleType), out _);

			if (resultTypeIsFloat)
			{
				return new IntToFloatExtensionExpression(expr, isSigned, resultType, CurrentPosition);
			}
			else
			{
				return new IntToIntExtensionExpression(expr, isSigned, resultType, CurrentPosition);
			}
		}

		private Expression AutoDereferenceIfPointer(Expression expr) => AutoDereferenceIfPointer(expr, false);

		private Expression AutoDereferenceIfPointer(Expression expr, bool excludeNewRefs)
		{
			if (CheckStubForError(expr)) return new StubForErrorExpression(CurrentPosition);

			if (!expr.ResultTypeSpec.IsRef || expr is DoNotAutoDereferenceIfPointerExpression) return expr;

			if (excludeNewRefs && (expr is GetPointerToVarExpression || expr is CallConstructorExpression)) return expr;

			return new PointerDereferenceExpression(expr, CurrentPosition);
		}

		private TypeSpec GetWiderType(TypeSpec first, TypeSpec second)
		{
			return _typeAnalyzer.CheckTypeMatching(first, second, out _) ? first : second;
		}

		private bool CheckStubForError(params Expression[] expressions)
		{
			return expressions.Any(x => x is StubForErrorExpression);
		}

		private VariableCreatingExpression CreateTempVar(TypeSpec type)
		{
			string baseName = $"temp_var_{type.Type.Name}";
			string name = baseName;

			var variables = _blocks.Peek().Variables;
			int i = 0;
			while (variables.ContainsKey(name))
			{
				name = $"{baseName}_{i}";
				i++;
			}

			CodeBlock block = _blocks.Peek();
			var tempVar = new VariableCreatingExpression(name, type, true, CurrentPosition);
			block.Variables[name] = new(type, !type.IsRef);

			return tempVar;
		}

	}
}
