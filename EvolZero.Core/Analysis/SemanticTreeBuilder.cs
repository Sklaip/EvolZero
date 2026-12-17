using EvolZero.Core.Analysis.Semantic;
using EvolZero.Core.LogicModels;
using EvolZero.Core.LogicModels.Expressions;
using EvolZero.Core.LogicModels.Statements;
using EvolZero.Core.MemebersModels;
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

		public PositionInSources CurrentPosition { get; set; }

		private class Var(TypeSpec type, bool isInit)
		{
			public TypeSpec Type { get; set; } = type;
			public bool IsInit { get; set; } = isInit;
		}

		private class Field(VariableDesc type, bool isInit)
		{
			public VariableDesc Type { get; set; } = type;
			public bool IsInit { get; set; } = isInit;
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
			var childs = new List<ILogicModel>();
			var statement = new ClassStatement(typeDesc, childs, CurrentPosition);

			CodeBlock block = _blocks.Peek();
			block.StatementChilds.Add(statement);

			_blocks.Push(new CodeBlock(statement, childs, [], null, null, statement));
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

			var classFields = currentClass.TypeDesc.Variables.Values.Select(x => (x.Name, new Field(x, true))).ToDictionary();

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

			var classFields = currentClass?.TypeDesc.Variables.Values.Select(x => (x.Name, new Field(x, false))).ToDictionary();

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
			bool needCast = _semanticsValidator.CheckNeedCastReturnResult(currentFunction, returnResult, CurrentPosition);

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

			if (!_semanticsValidator.ValidateArithmeticOperands(leftAccessor.ResultTypeSpec, rightAccessor.ResultTypeSpec, operand, CurrentPosition))
			{
				return new StubForErrorExpression(CurrentPosition);
			}

			var resultType = GetCommonNumericType(leftAccessor.ResultTypeSpec, rightAccessor.ResultTypeSpec);
			leftAccessor = ImplicitIntExtenssion(leftAccessor, resultType);
			rightAccessor = ImplicitIntExtenssion(rightAccessor, resultType);

			return new SimpleBinaryOperationExpression(operation, leftAccessor, rightAccessor, resultType, CurrentPosition);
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

			var commonType = GetCommonNumericType(leftAccessor.ResultTypeSpec, rightAccessor.ResultTypeSpec);
			leftAccessor = ImplicitIntExtenssion(leftAccessor, commonType);
			rightAccessor = ImplicitIntExtenssion(rightAccessor, commonType);

			bool signed = commonType.Type is FloatTypeDesc ? true : isSigned.Value;
			return new CompareOperationExpression(compareOperator, signed, leftAccessor, rightAccessor, boolTypeSpec, CurrentPosition);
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

		public Expression CreateShort(BigInteger num)
		{
			return new NumConstExpression(new TypeSpec(_semanticsValidator.GetType("short")), BaseTypes.Short, num, CurrentPosition);
		}

		public Expression CreateByte(BigInteger num)
		{
			return new NumConstExpression(new TypeSpec(_semanticsValidator.GetType("byte")), BaseTypes.Byte, num, CurrentPosition);
		}

		public Expression CreateDouble(double num)
		{
			return new FloatConstExpression(new TypeSpec(_semanticsValidator.GetType("double")), BaseTypes.Double, num, CurrentPosition);
		}

		public Expression CreateFloat(double num)
		{
			return new FloatConstExpression(new TypeSpec(_semanticsValidator.GetType("float")), BaseTypes.Float, num, CurrentPosition);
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
			block.Variables[name] = new(declaring, !declaring.IsRef && declaring.Type.IsBaseType);

			if (declaring.IsRef)
			{
				res = new DoNotAutoDereferenceIfPointerExpression(res, !declaring.IsOwner, res.Pos);
			}

			_refsManager.AddTypeIfGeneric(declaring);

			return res;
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

				if (block.CurrentClassFields == null || !block.CurrentClassFields.TryGetValue(name, out var field))
				{
					_semanticsValidator.ReportVariableOrFieldNotDeclared(name, CurrentPosition);
					return new StubForErrorExpression(CurrentPosition);
				}

				TypeSpec fieldDeclaring = field.Type.Declaring;

				Expression thisGetting = new AppealToThisExpression(currentClass, CurrentPosition);
				thisGetting = new PointerDereferenceExpression(thisGetting, CurrentPosition);

				return new StructureFieldAccessExpression(field.Type, thisGetting, fieldDeclaring, field.IsInit, CurrentPosition);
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
			if (expr.ResultTypeSpec.Equals(resultType)) return expr;

			var fromType = expr.ResultTypeSpec;

			if (fromType.Type is FloatTypeDesc && resultType.Type is FloatTypeDesc)
			{
				// Расширение float->double; для сужения используем trunc (на случай явных/внутренних приведений).
				if (_typeAnalyzer.CheckTypeMatching(resultType, fromType, out _))
					return new FloatToFloatExpression(expr, resultType, CurrentPosition);
				return new FloatTruncExpression(expr, resultType, CurrentPosition);
			}

			if (fromType.Type is IntegerTypeDesc && resultType.Type is FloatTypeDesc)
			{
				return new IntToFloatExtensionExpression(expr, _semanticsValidator.IsSignedInteger(fromType), resultType, CurrentPosition);
			}

			if (fromType.Type is FloatTypeDesc && resultType.Type is IntegerTypeDesc)
			{
				return new FloatToIntExpression(expr, _semanticsValidator.IsSignedInteger(resultType), resultType, CurrentPosition);
			}

			if (fromType.Type is IntegerTypeDesc && resultType.Type is IntegerTypeDesc)
			{
				if (_typeAnalyzer.CheckTypeMatching(resultType, fromType, out _))
					return new IntToIntExtensionExpression(expr, _semanticsValidator.IsSignedInteger(fromType), resultType, CurrentPosition);
				return new IntTruncExpression(expr, resultType, CurrentPosition);
			}

			return new CastExpression(expr, resultType, CurrentPosition);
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
			if (first.Equals(second)) return first;
			if (_typeAnalyzer.CheckTypeMatching(first, second, out _)) return first;
			if (_typeAnalyzer.CheckTypeMatching(second, first, out _)) return second;
			return first;
		}

		private TypeSpec GetCommonNumericType(TypeSpec first, TypeSpec second)
		{
			if (first.Type is FloatTypeDesc || second.Type is FloatTypeDesc)
			{
				// Неявное приведение big-int -> float/double запрещено (потеря точности).
				if (first.Type is IntegerTypeDesc && !CanImplicitlyConvertIntegerToFloat(first, second))
					return first;
				if (second.Type is IntegerTypeDesc && !CanImplicitlyConvertIntegerToFloat(second, first))
					return first;

				if (first.Type.Name == "double" || second.Type.Name == "double")
					return new TypeSpec(_semanticsValidator.GetType("double"));
				return new TypeSpec(_semanticsValidator.GetType("float"));
			}

			if (first.Equals(second))
				return PromoteSmallInteger(first);

			string l = first.Type.Name;
			string r = second.Type.Name;

			if (l == "ulong" || r == "ulong")
			{
				if (l == "ulong" && r == "ulong") return first;
				string other = l == "ulong" ? r : l;
				if (other is "byte" or "ushort" or "uint") return new TypeSpec(_semanticsValidator.GetType("ulong"));
				return first; // несовместимо, валидатор отклонит
			}

			if (l == "long" || r == "long") return new TypeSpec(_semanticsValidator.GetType("long"));

			if (l == "uint" || r == "uint")
			{
				string other = l == "uint" ? r : l;
				if (other is "sbyte" or "short" or "int") return new TypeSpec(_semanticsValidator.GetType("long"));
				return new TypeSpec(_semanticsValidator.GetType("uint"));
			}

			return new TypeSpec(_semanticsValidator.GetType("int"));
		}

		private bool CanImplicitlyConvertIntegerToFloat(TypeSpec intType, TypeSpec floatType)
		{
			string i = intType.Type.Name;
			string f = floatType.Type.Name == "double" ? "double" : "float";
			if (f == "double")
				return i is "byte" or "sbyte" or "short" or "ushort" or "int" or "uint";
			return i is "byte" or "sbyte" or "short" or "ushort";
		}

		private static int IntegerRank(TypeSpec type)
		{
			return type.Type.Name switch
			{
				"byte" => 1,
				"sbyte" => 1,
				"short" => 2,
				"ushort" => 2,
				"int" => 3,
				"uint" => 3,
				"long" => 4,
				"ulong" => 4,
				_ => 0
			};
		}

		private TypeSpec PromoteSmallInteger(TypeSpec type)
		{
			if (type.Type.Name is "byte" or "sbyte" or "short" or "ushort")
				return new TypeSpec(_semanticsValidator.GetType("int"));
			return type;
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
