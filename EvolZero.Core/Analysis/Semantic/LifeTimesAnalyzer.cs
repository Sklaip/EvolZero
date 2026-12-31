using EvolZero.Core.LogicModels.Expressions;
using EvolZero.Core.LogicModels.Statements;
using EvolZero.Core.MemebersModels;
using EvolZero.Core.Services;
using System.Reflection;

namespace EvolZero.Core.Analysis.Semantic
{
	public class LifeTimesAnalyzer : SemanticTreeVisitor<ValueMeta?>
	{
		public const string LIFETIMES_LAYER = "LifeTimesAnalyzer";

		private int _currentBlockNum = -1; // -1 чтобы был 0, потому что при первом входе в HandleStatemetChilds будет инкремент
		private Dictionary<string, VarMeta> _vars = new();
		private Stack<CurrentBlock> _currentBlocks = new();
		private readonly ErrorsBag _errorsBag;
		private VarMeta? _currentClass;
		private Dictionary<string, VarMeta>? _currentClassFields;
		private TypeDesc? _currentDesc;
		private DestructorStatement? _currentDestructor;
		private Dictionary<VarMeta, Lifetime> _necessaryOwnershipTransfers = new();

		/// <summary>
		/// последовательность передач значений (например присвоение в переменную, передача в качестве аргумента функции)
		/// </summary>
		private ValueTransmissionsSequence _transmissionsSequence = new();

		private IFunctionalBlockStatement? _currentFunc = null;

		private ILifitemesBypassConsumer _lifetimesConsumer;

		/// <summary>
		/// Стек анализа конструкций if/else. Позволяет изолировать состояние переменных
		/// между параллельными ветками (if/else-if/else): каждая ветка анализируется от
		/// общего состояния на входе, а после всей конструкции средства совмещаются.
		/// </summary>
		private Stack<IfAnalysis> _ifAnalyses = new();

		class IfAnalysis
		{
			public Dictionary<string, VarMetaState> Snapshot { get; } = new();
			public HashSet<string> DestructedInAnyBranch { get; } = new();
		}

		class VarMetaState
		{
			public readonly VarMeta Var;
			public readonly Lifetime Lifetime;
			public readonly bool IsDestructed;
			public readonly bool IsInitialized;
			public readonly List<VarMeta> Aliases;
			public readonly List<VarMeta> IsAliaseTo;
			public readonly List<VarMeta> LinkedVars;
			public readonly int AliasesCount;
			public readonly int IsAliaseToCount;
			public readonly int LinkedVarsCount;

			public VarMetaState(VarMeta meta)
			{
				Var = meta;
				Lifetime = meta.Lifetime;
				IsDestructed = meta.IsDestructed;
				IsInitialized = meta.IsInitialized;
				Aliases = meta.Aliases;
				AliasesCount = meta.Aliases.Count;
				IsAliaseTo = meta.IsAliaseTo;
				IsAliaseToCount = meta.IsAliaseTo.Count;
				LinkedVars = meta.LinkedVars;
				LinkedVarsCount = meta.LinkedVars.Count;
			}

			public void Restore()
			{
				Var.Lifetime = Lifetime;
				Var.IsDestructed = IsDestructed;
				Var.IsInitialized = IsInitialized;

				Truncate(Aliases, AliasesCount);
				Truncate(IsAliaseTo, IsAliaseToCount);
				Truncate(LinkedVars, LinkedVarsCount);
			}

			private static void Truncate(List<VarMeta> list, int count)
			{
				if (list.Count > count) list.RemoveRange(count, list.Count - count);
			}
		}

		private record ArgHandlerRes(TransmissionMeta Transmission, LinkType LinkWithThis, LinkType LinkWithReturn);
		private record ReturnLifetimeRule(LinkType LinkWithThis, bool IsFlipped);
		private record ArgLifetimeRule(bool IsFlipped, LinkType LinkWithThis, LinkType LinkWithReturn);

		private enum LinkType
		{
			NoExist,
			MoreThanOrEqual,
			LessThanOrEqual
		}

		class CurrentBlock(Statement codeBlock)
		{
			public Statement CodeBlock { get; } = codeBlock;
			public List<ValueMeta> Vars { get; } = new();
			public bool IsDestructed { get; set; }
		}

		public LifeTimesAnalyzer(ErrorsBag errorsBag, ILifitemesBypassConsumer lifetimesConsumer)
		{
			_errorsBag = errorsBag;
			_lifetimesConsumer = lifetimesConsumer;
		}

		private void AddLifetimeError(string errorCode, string message, PositionInSources pos)
		{
			_errorsBag.AddError(LIFETIMES_LAYER, errorCode, message, pos);
		}

		protected override void HandleClass(ClassStatement statement)
		{
			_currentDesc = statement.TypeDesc;
			_currentClass = new VarMeta(Lifetime.ForThis(), false, true, false);
			_currentClass.DebugName = "this";

			_currentClassFields = statement.TypeDesc.Variables.Values
				.Select(x => (x.Name, new VarMeta(Lifetime.ForThis(), false, false, false, _currentClass)
				{
					DebugName = x.Name
				}
				)).ToDictionary();

			base.HandleClass(statement);

			_currentClass = null;
			_currentClassFields = null;
			_currentDesc = null;
		}

		protected override void HandleFunctionalBlock<TBlock>(TBlock statement)
		{
			if (statement.BlockDesc.IsUnsafe) return;
			base.HandleFunctionalBlock(statement);

			_currentBlocks = new();
			_vars = new();
			_currentBlockNum = -1;
		}

		protected override void HandleStatemetChilds(Statement statement)
		{
			if (statement is BlockStatement block && block.IsUnsafe) return;

			_currentBlocks.Push(new(statement));
			_currentBlockNum++;

			bool isFuncStm = false;
			if (statement is IFunctionalBlockStatement fst)
			{
				isFuncStm = true;
				_currentFunc = fst;

				foreach (var argument in fst.Arguments)
				{
					(Lifetime lifetime, bool connected) = DefineArgumentLifetime(argument, fst.Lifetimes);

					var variable = new VarMeta(lifetime, false, true, false)
					{
						DebugName = argument.Name,
						Name = argument.Name
					};

					_vars.Add(argument.Name, variable);

					if (connected && argument.Declaring.IsOwner)
					{
						_necessaryOwnershipTransfers[variable] = lifetime;
					}

					var value = new ValueMeta()
					{
						Expr = new VariableAccessExpression(argument.Name, argument.Declaring, true, statement.Pos),
						VarData = variable
					};

					_currentBlocks.Peek().Vars.Add(value);
				}
			}

			if (statement is DestructorStatement destructor)
			{
				_currentDestructor = destructor;
				base.HandleStatemetChilds(statement);
				_currentDestructor = null;
			}
			else
			{
				base.HandleStatemetChilds(statement);
			}

			if (isFuncStm && _necessaryOwnershipTransfers.Count > 0)
			{
				foreach (var argument in _necessaryOwnershipTransfers.Keys)
				{
					// TODO: выводить эту ошибку на самом аргументе и писать чеза область (this там, return)
					AddLifetimeError("LT016", $"Для own-аргумента {argument.Name} установлено требование к передаче в область с определенным временем жизни", statement.Pos);
				}

				_necessaryOwnershipTransfers.Clear();
			}

			_currentBlockNum--;

			DestructLifetimes();
			_currentBlocks.Pop();
		}

		protected override void HandleWhileStatement(WhileStatement statement)
		{
			//все текущие недеинициализированные переменные
			var sourceVars = _vars.Values.Where(x => !x.IsDestructed).ToList();

			base.HandleWhileStatement(statement);

			//недеинициализированные перменные после выполнения while
			var afterExecuteVars = _vars.Values.Where(x => !x.IsDestructed).ToHashSet();

			//переменные которые были деинициализированы внутри while
			var destructedInWhileVars = sourceVars.Where(x => !afterExecuteVars.Contains(x)).ToList();

			if (destructedInWhileVars.Count > 0)
			{
				AddLifetimeError("LT014", "Переменные созданные за блоком while не должны быть " +
					"деинициализированны внутри тела цикла.", statement.Pos);
			}
		}

		protected override void HandleIfStatement(IfStatement statement)
		{
			_lifetimesConsumer.EnterToIfStatement(statement);

			var analysis = new IfAnalysis();
			foreach (var (name, meta) in _vars)
			{
				analysis.Snapshot[name] = new VarMetaState(meta);
			}

			_ifAnalyses.Push(analysis);

			try
			{
				base.HandleIfStatement(statement);
				MergeDestructedState(analysis);
			}
			finally
			{
				_ifAnalyses.Pop();
				_lifetimesConsumer.ExitFromIfStatement(statement);
			}
		}

		/// <summary>Возвращает переменные к состоянию на входе в конструкцию if/else, чтобы ветки не видели изменения соседних.</summary>
		private void RestoreVariablesToSnapshot()
		{
			var snapshot = _ifAnalyses.Peek().Snapshot;
			foreach (var (name, state) in snapshot)
			{
				state.Restore();
				_vars[name] = state.Var;
			}
		}

		/// <summary>Запоминает, какие переменные были деинициализированы в только что обработанной ветке.</summary>
		private void CollectDestructedVariables()
		{
			var analysis = _ifAnalyses.Peek();
			foreach (var name in analysis.Snapshot.Keys)
			{
				if (_vars.TryGetValue(name, out var meta) && meta.IsDestructed)
					analysis.DestructedInAnyBranch.Add(name);
			}
		}

		/// <summary>
		/// После обработки всех веток любая переменная, деинициализированная хотя бы в одной
		/// ветке, считается деинициализированной и после всей конструкции if/else.
		/// </summary>
		private void MergeDestructedState(IfAnalysis analysis)
		{
			foreach (var name in analysis.DestructedInAnyBranch)
			{
				if (_vars.TryGetValue(name, out var meta))
					meta.IsDestructed = true;
			}
		}

		protected override void HandleIfChilds(IfStatement statement)
		{
			RestoreVariablesToSnapshot();
			_lifetimesConsumer.HandleConditionSubStatement(statement);
			base.HandleIfChilds(statement);
			CollectDestructedVariables();
		}

		protected override void HandleElseIfChilds(IfStatement statement)
		{
			RestoreVariablesToSnapshot();
			_lifetimesConsumer.HandleConditionSubStatement(statement);
			base.HandleElseIfChilds(statement);
			CollectDestructedVariables();
		}

		protected override void HandleElseChilds(Statement statement)
		{
			RestoreVariablesToSnapshot();
			_lifetimesConsumer.HandleConditionSubStatement(statement);
			base.HandleElseChilds(statement);
			CollectDestructedVariables();
		}

		protected override void SubTreeEnd(ValueMeta? value)
		{
			if (value == null) return;

			if (value.IsAnonymous && value.Expr.ResultTypeSpec.IsRef && value.Expr.ResultTypeSpec.IsOwner)
			{
				//ToDestructPointer(value);
			}
		}

		protected override ValueMeta AllocateHeapMemory(AllocateHeapMemoryToType expr)
		{
			return new ValueMeta()
			{
				Expr = expr
			};
		}

		protected override ValueMeta? PointerDereference(PointerDereferenceExpression expr)
		{
			var res = base.PointerDereference(expr);
			if (res == null) return null;

			res.Expr = expr;
			return res;
		}

		protected override ValueMeta CallConstructor(CallConstructorExpression expr)
		{
			// обнуляем текущий лайфтайм в который сейчас происходит присвоение
			var transmission = _transmissionsSequence.GetCurrent();
			_transmissionsSequence.AddNull();

			var acceptedArguments = expr.Constructor.Arguments;
			var passedArguments = expr.Arguments;
			var (returnRule, argRules) = ParseLifetimes(acceptedArguments, expr.Constructor.Lifetimes);

			var thisGetting = HandleExpression(expr.MemoryGetting);

			var result = new ValueMeta()
			{
				Expr = expr
			};

			// возвращаем лайфтайм обратно
			_transmissionsSequence.RemoveCurrent();

			var resultLifetimeConstraints = new List<Lifetime>();

			for (int i = 0; i < acceptedArguments.Length; i++)
			{
				var res = ResolveLifetime(argRules[i], transmission, transmission);

				if (res.LinkWithReturn == LinkType.NoExist && res.LinkWithThis == LinkType.NoExist)
				{
					// если нету связи с this или return в _transmissionsSequence пихаем новый лайфтайм,
					// чтобы следующий код не подцепил лайфтайм в которы сейчас происходит присвоение
					_transmissionsSequence.AddLifetime(new Lifetime(_currentBlockNum + 1));

					var arg = HandleExpression(passedArguments[i]);
					if (arg != null)
					{
						PassToArgumentHandler(acceptedArguments[i], arg, res);
					}

					_transmissionsSequence.RemoveCurrent();
				}
				else
				{
					// если связь с this или return есть, то в _transmissionsSequence не пихаем ничего,
					// чтобы следующий код смог получить лайфтайм в который сейчас происходит просвоение
					var arg = HandleExpression(passedArguments[i]);
					if (arg == null) continue;

					PassToArgumentHandler(acceptedArguments[i], arg, res);

					if (transmission.Value != null && !arg.IsAnonymous)
					{
						arg.VarData!.SetAliase(transmission.Value.Meta);
						var linkType = (res.LinkWithReturn != LinkType.NoExist) ? res.LinkWithReturn : res.LinkWithThis;
						SetAliaseByLinkType(linkType, arg.VarData!, transmission.Value.Meta);
						resultLifetimeConstraints.Add(res.Transmission.GetRealLifetime()!.Value);
					}
				}
			}

			ResolveLifetimeConstraints(thisGetting?.VarData, returnRule, resultLifetimeConstraints);
			var lastAssignLifetime = transmission.GetRealLifetime();
			if (lastAssignLifetime != null && resultLifetimeConstraints.Any(x => !CheckLifetimes(x, lastAssignLifetime.Value)))
			{
				ErrorLT002(expr.Pos);
			}

			return result;
		}

		protected override ValueMeta GetPointerToVar(GetPointerToVarExpression expr)
		{
			var lifteime = base.GetPointerToVar(expr);
			if (lifteime?.VarData == null)
				throw new NotImplementedException(); // такой хуйни быть не должно

			return new ValueMeta()
			{
				Expr = expr,
				VarData = lifteime.VarData
			};
		}

		protected override ValueMeta CreateGlobalArray(GlobalArrayExpression expr)
		{
			// TODO: вроде array называется global, а вроде мы его потом удалять будем. Хуета какая-то
			return new ValueMeta()
			{
				Expr = expr,
				VarData = new VarMeta(Lifetime.ForGlobal(), false, true, false)
			};
		}

		protected override ValueMeta AppealToThis(AppealToThisExpression expr)
		{
			return new ValueMeta()
			{
				Expr = expr,
				VarData = _currentClass
			};
		}

		protected override ValueMeta? ArrayCellAccess(ArrayCellAccessExpression expr)
		{
			var arrayGetting = HandleExpression(expr.ArrayGetting);

			if (arrayGetting == null)
				return null;

			if (arrayGetting.VarData == null)
				throw new NotImplementedException(); // такой хуйни быть не должно

			// Ячейка массива изначально не инициализирована, даже если сам массив доступен.
			var meta = new VarMeta(arrayGetting.VarData.Lifetime, false, false, false, arrayGetting.VarData);

			return new ValueMeta()
			{
				Expr = expr,
				VarData = meta
			};
		}


		protected override ValueMeta? StructureFiledAccess(StructureFieldAccessExpression expr)
		{
			var structureGetting = HandleExpression(expr.StructureGetting);

			if (structureGetting == null)
				return null; // ошибка уже зарегистрирована (например, обращение к деинициализированной ссылке)

			if (structureGetting.VarData == null)
				throw new NotImplementedException(); // такой хуйни быть не должно

			VarMeta meta;
			if (structureGetting.Expr is AppealToThisExpression)
			{
				if (_currentClassFields == null)
					throw new NotImplementedException(); // такой хуйни быть не должно
				meta = _currentClassFields[expr.Field.Name];
				meta.IsInitialized = expr.IsInitialized;
			}
			else
			{
				meta = new VarMeta(structureGetting.VarData.Lifetime, false, expr.IsInitialized, false);
				meta.DebugName = expr.Field.Name;
			}

			meta.SetParent(structureGetting.VarData);

			return new ValueMeta()
			{
				Expr = expr,
				VarData = meta
			};
		}

		protected override ValueMeta? VarAccess(VariableAccessExpression expr)
		{
			_vars.TryGetValue(expr.Name, out var varMeta);

			if (varMeta == null) throw new NotImplementedException();

			if (varMeta.IsDestructed)
			{
				_errorsBag.AddError(LIFETIMES_LAYER, "LT001", $"Нет доступа к деинициализированной ссылке '{expr.Name}'", expr.Pos);
			}

			varMeta.IsInitialized = expr.IsInitialized;

			return new ValueMeta()
			{
				Expr = expr,
				VarData = varMeta,
				IsLocal = true
			};
		}

		protected override ValueMeta? CallFunction(CallFunctionExpression expr)
		{

			Argument[] acceptedArguments = expr.Function.Arguments;
			Expression[] passedArguments = expr.Arguments;
			LifetimeDecl[] lifetimes = expr.Function.Lifetimes;

			return CallFunctionOrMethod(expr, null, acceptedArguments, passedArguments, lifetimes);
		}

		protected override ValueMeta? CallMethod(CallMethodExpression expr)
		{

			Argument[] acceptedArguments = expr.Method.Arguments;
			Expression[] passedArguments = expr.Arguments;
			LifetimeDecl[] lifetimes = expr.Method.Lifetimes;

			return CallFunctionOrMethod(expr, expr.InstanceGetting, acceptedArguments, passedArguments, lifetimes);
		}

		private ValueMeta? CallFunctionOrMethod(Expression expr, Expression? instanceGetting, Argument[] acceptedArguments,
			Expression[] passedArguments, LifetimeDecl[] lifetimes)
		{
			int i = 0;

			if (expr.Pos.Line == 222)
			{

			}

			var lastAssignTransmission = _transmissionsSequence.GetCurrent();
			var lastAssignLifetime = lastAssignTransmission.GetRealLifetime();

			VarMeta? varMeta = null;
			if (lastAssignLifetime != null)
			{
				varMeta = new VarMeta(lastAssignLifetime.Value, false, true, true);
			}

			var result = new ValueMeta()
			{
				Expr = expr,
				VarData = varMeta
			};

			var resultLifetimeConstraints = new List<Lifetime>();

			ValueMeta? thisGetting = null; // если это метод класса, здесь будет лайфтайм this, если обычная функция, то просто null
			if (instanceGetting != null)
			{
				// обнуляем текущий лайфтайм в который сейчас происходит присвоение
				_transmissionsSequence.AddNull();

				thisGetting = HandleExpression(instanceGetting);

				// возвращаем лайфтайм обратно
				_transmissionsSequence.RemoveCurrent();
			}

			var (returnRule, argRules) = ParseLifetimes(acceptedArguments, lifetimes);
			var instanceTransmission = new TransmissionMeta(thisGetting);

			// TODO: для функций с бесконечным количеством аргументов (printf например) не будут проверяться переданные аргументы, которые выъодят за acceptedArguments.Length
			for (; i < acceptedArguments.Length; i++)
			{
				var res = ResolveLifetime(argRules[i], instanceTransmission, lastAssignTransmission);

				bool addedTransmission = false;
				if (res.LinkWithThis != LinkType.NoExist)
				{
					if (thisGetting == null) throw new NotImplementedException();
					if (!thisGetting.IsAnonymous)
					{
						_transmissionsSequence.AddValue(thisGetting);
						addedTransmission = true;
					}
				}
				else if (res.LinkWithReturn == LinkType.NoExist)
				{
					_transmissionsSequence.AddLifetime(new Lifetime(_currentBlockNum + 1));
					addedTransmission = true;
				}

				var arg = HandleExpression(passedArguments[i]);
				if (arg == null)
				{
					if (addedTransmission) _transmissionsSequence.RemoveCurrent();
					continue;
				}

				PassToArgumentHandler(acceptedArguments[i], arg, res);

				if (res.LinkWithReturn != LinkType.NoExist && !arg.IsAnonymous)
				{
					if (lastAssignTransmission.Value == null) throw new NotImplementedException();

					SetAliaseByLinkType(res.LinkWithReturn, arg.VarData!, lastAssignTransmission.Value.Meta);
					resultLifetimeConstraints.Add(res.Transmission.GetRealLifetime()!.Value);
				}

				if (res.LinkWithThis != LinkType.NoExist && !arg.IsAnonymous)
				{
					if (thisGetting == null) throw new NotImplementedException();
					if (!thisGetting.IsAnonymous)
						SetAliaseByLinkType(res.LinkWithThis, arg.VarData!, thisGetting?.VarData!);
				}

				if (addedTransmission) _transmissionsSequence.RemoveCurrent();
			}

			if (returnRule != null && lastAssignTransmission.Value != null && thisGetting?.VarData != null)
			{
				SetAliaseByLinkType(returnRule.LinkWithThis, lastAssignTransmission.Value.Meta, thisGetting.VarData);
			}

			ResolveLifetimeConstraints(thisGetting?.VarData, returnRule, resultLifetimeConstraints);
			if (lastAssignLifetime != null && resultLifetimeConstraints.Any(x => !CheckLifetimes(x, lastAssignLifetime.Value)))
			{
				ErrorLT002(expr.Pos);
			}

			return result;
		}

		protected override ValueMeta? CreateVar(VariableCreatingExpression expr)
		{
			var currentVar = new VarMeta(new Lifetime(_currentBlockNum), false, expr.IsInitialized, false)
			{
				Name = expr.Name,
				DebugName = expr.Name
			};

			_vars[expr.Name] = currentVar;

			var lifetime = new ValueMeta()
			{
				Expr = new VariableAccessExpression(expr.Name, expr.ResultTypeSpec, expr.IsInitialized, expr.Pos),
				VarData = currentVar
			};

			_currentBlocks.Peek().Vars.Add(lifetime);

			return lifetime;
		}

		protected override ValueMeta? SimpleBinaryOperationHandle(SimpleBinaryOperationExpression expr)
		{
			switch (expr.OperationType)
			{
				case BinaryOperation.Assing:
					{
						ValueMeta? left = HandleExpression(expr.LeftExpression);

						_transmissionsSequence.AddValue(left);
						ValueMeta? right = HandleExpression(expr.RightExpression);
						_transmissionsSequence.RemoveCurrent();

						if (right == null || left == null) return null;

						AssignHandler(left, right);

						// Инициализатор объекта создаёт встроенную временную переменную (val),
						// чьё содержимое целиком скопировано влево: разрушать её нельзя.
						if (expr.RightExpression is ObjectInitializerExpression && right.VarData != null)
							right.VarData.IsDestructed = true;

						return left;
					}
				default:
					{
						_transmissionsSequence.AddNull();

						HandleExpression(expr.LeftExpression);
						HandleExpression(expr.RightExpression);

						_transmissionsSequence.RemoveCurrent();

						return null;
					}
			}
		}

		protected override ValueMeta? Exchange(ExchangeExpression expr)
		{
			ValueMeta? target = HandleExpression(expr.Target);
			ValueMeta? value = HandleExpression(expr.Value);

			if (target == null || value == null) return null;

			if (!NeedCheck(target.Expr) || !NeedCheck(value.Expr)) return target;

			if (target.VarData == null)
			{
				throw new NotImplementedException(); // такой хуйни быть не должно
			}

			if (!value.IsAnonymous)
			{
				if (value.VarData!.IsDestructed || !value.VarData.IsInitialized)
					return null;

				if (!CheckLifetimes(value.VarData, target.VarData))
				{
					ErrorLT002(target.Expr.Pos);
					return null;
				}
			}

			var varIsOwner = IsOwning(target.Expr);

			if (target.VarData == null)
				throw new NotImplementedException(); // такой хуйни быть не должно

			if (varIsOwner)
			{
				if (!CheckOwnerRef(value)) return null;
				GiveAwayOwnership(new TransmissionMeta(target), value);
			}
			else
			{
				AssignBorrowRef(target, value);
			}

			target.VarData.IsInitialized = true;
			target.IsStrippedViaExchange = true;
			target.VarData.IsAnonymous = true;


			return target;
		}

		protected override ValueMeta? HandleReturnStatement(ReturnStatement statement)
		{
			var returnStatementLifetime = DefineReturnLifetime(_currentFunc!.Lifetimes);

			_transmissionsSequence.AddLifetime(returnStatementLifetime);
			var returnedValue = base.HandleReturnStatement(statement);
			_transmissionsSequence.RemoveCurrent();

			// TODO: тут надо попытаться объеденить логику с другой логикой передачи владения, например впихнуть вызов DeinitializeGivenAwayPointerвместо проверок прямо тут

			var returnedExpr = returnedValue?.Expr;
			if (returnedExpr != null && NeedCheck(_currentFunc.ReturnType))
			{
				if (IsOwning(_currentFunc.ReturnType) && !IsOwning(returnedExpr))
				{
					AddLifetimeError("LT005", "Возвращаемая ссылка должна быть владеющей (refo)", returnedExpr.Pos);
					return null;
				}

				if (IsBorrow(_currentFunc.ReturnType) && returnedValue!.IsAnonymous && IsOwning(returnedExpr))
				{
					AddLifetimeError("LT009", "Анонимные ссылки (например, результат 'new') можно присваивать только во владеющие (refo) ссылки", returnedExpr.Pos);
					return null;
				}

				if (!IsOwning(_currentFunc.ReturnType) && returnedValue!.VarData != null
					&& !CheckLifetimes(returnedValue.VarData.Lifetime, returnStatementLifetime))
				{
					// TODO: тут нормальный текст ошибки написать
					AddLifetimeError("LT005", "Недопустимое время жизни возвращаемого значения.", returnedExpr.Pos);
					return null;
				}

				if (IsOwning(_currentFunc.ReturnType))
				{
					if ((returnedExpr is StructureFieldAccessExpression or ArrayCellAccessExpression))
					{
						AddLifetimeError("LT004", "Нельзя снимать владеющую (refo) ссылку с поля класса внутри return", returnedExpr.Pos);
						return null;
					}

					if (returnedValue?.VarData != null)
					{
						var aliases = returnedValue?.VarData.Aliases;
						if (aliases != null && aliases.Any(x => x.Lifetime.IsNegative))
						{
							AddLifetimeError("LT010", "Нельзя передавать владение ссылкой, у которой есть алиасы", returnedExpr.Pos);
							return null;
						}
					}
				}
			}

			if (returnedValue?.VarData != null)
			{
				if (returnedValue.VarData.LinkedVarsExists)
				{
					AddLifetimeError("LT012", "Возвращаемая ссылка не должна иметь связанных ссылок!", returnedValue.Expr.Pos);
					return null;
				}

				if (returnedValue.VarData.IsAliaseToSomething && !CheckByAliaseLifetimes(returnedValue.VarData, returnStatementLifetime))
				{
					AddLifetimeError("LT013", "Возвращаемая ссылка не должна быть алисом на " +
						"ссылки с недостаточным для инструкции return временем жизни!", returnedValue.Expr.Pos);
					return null;
				}

				CheckNecessaryOwnershipTransfer(returnStatementLifetime, returnedValue.VarData, returnedValue.Expr);
			}

			DestructLifetimes(returnedValue?.VarData);

			if (_currentDestructor != null)
			{
				foreach (var newStatement in _lifetimesConsumer.HandleDestructor(_currentDesc!, _currentDestructor))
				{
					AddToCurrentStatement(newStatement);
				}
			}

			return returnedValue;
		}

		protected override ValueMeta ObjectInitializerHandle(ObjectInitializerExpression expr)
		{
			var arrayGetting = HandleExpression(expr.ObjectToInit);

			if (arrayGetting == null)
				throw new NotImplementedException(); // такой хуйни быть не должно

			if (arrayGetting.VarData != null)
				arrayGetting.VarData.IsInitialized = true;

			var currentLifetime = _transmissionsSequence.GetCurrent().Lifetime ?? new Lifetime(_currentBlockNum + 1);

			foreach (var childExpr in expr.Expressions)
			{
				var right = HandleExpression(childExpr);
				if (right == null) continue; // null здесь возможно если при HandleExpression найдена ошибка

				var exprObjectToInit = expr.ByRef ? new PointerDereferenceExpression(expr.ObjectToInit, expr.Pos) : expr.ObjectToInit;
				var left = new ValueMeta()
				{
					//в indexGetting пихаем null потому что в AssignHandler не должен провоцировать анализ дочерних Expression.
					//А если каким-то образом произойдет вызов проверки indexGetting, то лучше пусть отъебнет нуллпоинтером, чем непредсказуемое поведение
					Expr = new ArrayCellAccessExpression(exprObjectToInit, null!, expr.ObjectToInit.Pos),
					IsStrippedViaExchange = true,
					VarData = new VarMeta(currentLifetime, false, false, false, arrayGetting.VarData)
				};

				AssignHandler(left, right);

				// Вложенный val-инициализатор создаёт временный массив, содержимое которого
				// скопировано в ячейку внешнего массива.
				if (right.VarData != null && right.Expr.ResultTypeSpec.IsOwner
					&& right.Expr.ResultTypeSpec.FisrtPhysicalQualifier is ArrayQualifier)
					right.VarData.IsDestructed = true;
			}

			return arrayGetting;
		}

		private void AssignHandler(ValueMeta target, ValueMeta value)
		{
			if (!NeedCheck(target.Expr) || !NeedCheck(value.Expr)) return;

			if (target.VarData == null)
			{
				throw new NotImplementedException(); // такой хуйни быть не должно
			}

			if (!value.IsAnonymous)
			{
				if (value.VarData!.IsDestructed || !value.VarData.IsInitialized)
					return; // ссылка была деинициализированна. Сюда оно может попасть если на предыдущих этапах уже случилась ошибка

				if (!CheckLifetimes(value.VarData, target.VarData))
				{
					ErrorLT002(target.Expr.Pos);
					return;
				}
			}

			var varIsOwner = IsOwning(target.Expr);

			if (varIsOwner)
			{
				if (!CheckOwnerRef(value)) return;

				if (target.VarData.IsInitialized)
				{
					if (!target.IsLocal)
					{
						AddLifetimeError("LT008", "Нельзя переназначать уже инициализированную ссылку, не являющуюся локальной (например, поле класса)", target.Expr.Pos);
						return;
					}

					ToDestructPointer(target, true); // удалям старую ссылку
				}

				GiveAwayOwnership(new TransmissionMeta(target), value);
			}
			else
			{
				AssignBorrowRef(target, value);
			}

			target.VarData.IsInitialized = true;
		}

		private void PassToArgumentHandler(Argument arg, ValueMeta value, ArgHandlerRes argInfo)
		{
			var argument = arg.Declaring;
			if (value.VarData?.IsDestructed == true)
			{
				_errorsBag.AddError(LIFETIMES_LAYER, "LT001",
					$"Нет доступа к деинициализированной ссылке", value.Expr.Pos); // TODO: выводить чо за именно аргумент
				return;
			}

			if (!NeedCheck(argument)) return;
			if (!NeedCheck(value.Expr)) return;

			if (IsBorrow(argument) && value.IsAnonymous && IsOwning(value.Expr))
			{
				AddLifetimeError("LT009", "Анонимные ссылки (например, результат 'new') можно присваивать только во владеющие (refo) ссылки", value.Expr.Pos);
				return;
			}

			var argumentTransmission = argInfo.Transmission;

			if (value.VarData != null && !CheckLifetimes(value.VarData.Lifetime, argumentTransmission.GetRealLifetime()!.Value))
			{
				ErrorLT002(value.Expr.Pos);
				return;
			}

			if (IsOwning(argument))
			{
				if (!CheckOwnerRef(value)) return;

				if (argInfo.LinkWithReturn != LinkType.NoExist || argInfo.LinkWithThis != LinkType.NoExist)
				{
					var transmission = argumentTransmission.Value != null
						? argumentTransmission : new TransmissionMeta(new Lifetime(_currentBlockNum + 1));

					GiveAwayOwnership(transmission, value);
				}
				else
				{
					if (!value.IsAnonymous)
						_lifetimesConsumer.GiveAwayOwnership(value.Expr, value.VarData, value.VarData?.Lifetime == new Lifetime(_currentBlockNum));

					DeinitializeGivenAwayPointer(argumentTransmission.GetRealLifetime()!.Value, value, true);
				}

			}
		}

		private void AssignBorrowRef(ValueMeta target, ValueMeta value)
		{
			if ((value.IsAnonymous && IsOwning(value.Expr)))
			{
				AddLifetimeError("LT009", "Анонимные ссылки (например, результат 'new') можно присваивать только во владеющие (refo) ссылки", value.Expr.Pos);
				return;
			}

			var targVar = target.VarData;
			if (targVar == null)
				throw new NotImplementedException(); // такой хуйни быть не должно

			value.VarData!.SetAliase(targVar);

			if (!targVar.Lifetime.LifetimeNumEquals(Lifetime.ForThis()) &&
				!targVar.Lifetime.LifetimeNumEquals(Lifetime.ForGlobal()) &&
				!targVar.Lifetime.LifetimeNumEquals(Lifetime.ForOuterArea()))
			{
				targVar.Lifetime = value.VarData!.Lifetime;
			}
		}

		private bool CheckOwnerRef(ValueMeta value)
		{
			if (!IsOwning(value.Expr))
			{
				AddLifetimeError("LT003", "Нельзя присвоить заимствованную (ref) ссылку во владеющую (refo) ссылку", value.Expr.Pos);
				return false;
			}

			if (value.Expr is StructureFieldAccessExpression or ArrayCellAccessExpression)
			{
				// снять владеющую ссылку с поля класса или с массива можно только через оператор <-,
				// чтобы поле не осталось деинициализированным, а старая ссылка ушла в приемник
				if (!value.IsStrippedViaExchange)
				{
					AddLifetimeError("LT006", "Снять владеющую ссылку с поля класса или ячейкимассива можно только через левую часть оператора '<-'", value.Expr.Pos);
					return false;
				}
			}

			return true;
		}

		private void ToDestructPointer(ValueMeta pointer, bool checkAliases, bool destructInlineValues = false)
		{
			if (pointer.VarData == null) throw new NotImplementedException(); // такой хуйни быть не должно

			if (checkAliases && pointer.VarData.AliasesExists)
			{
				AddLifetimeError("LT010", "Нельзя передавать владение ссылкой, у которой есть алиасы", pointer.Expr.Pos);
				return;
			}

			bool shouldDestruct = destructInlineValues
				? ShouldDestruct(pointer.Expr)
				: IsOwning(pointer.Expr);
			if (!pointer.VarData.IsInitialized || pointer.VarData.IsDestructed || !shouldDestruct)
				return;

			var expr = _lifetimesConsumer.PointerLifetimeEnd(pointer.Expr);
			if (expr != null)
			{
				AddToCurrentStatement(expr);
			}
		}

		private void GiveAwayOwnership(TransmissionMeta transmission, ValueMeta value)
		{
			if (transmission.IsNull) throw new NotImplementedException(); //такой хуйни быть не должно

			if (!value.IsAnonymous && !value.IsStrippedViaExchange)
				_lifetimesConsumer.GiveAwayOwnership(value.Expr, value.VarData, value.VarData.Lifetime == new Lifetime(_currentBlockNum));

			if (value.IsStrippedViaExchange)
			{
				if (value.VarData == null) throw new NotImplementedException(); //такой хуйни быть не должно

				if (transmission.Value != null)
				{
					(VarMeta target, Expression expr) = transmission.Value;

					if (!CheckLifetimes(target, value.VarData))
					{
						AddLifetimeError("LT007", "Время жизни целевой области меньше времени жизни объекта, с которого снимается ссылка", expr.Pos);
						return;
					}

					value.VarData.LinkVars(target);
					value.VarData.RemoveParent();
				}
				else
				{
					if (!CheckLifetimes(transmission.GetRealLifetime()!.Value, value.VarData.Lifetime))
					{
						AddLifetimeError("LT007", "Время жизни целевой области меньше времени жизни объекта, с которого снимается ссылка", value.Expr.Pos);
						return;
					}
				}

			}

			DeinitializeGivenAwayPointer(transmission.GetRealLifetime()!.Value, value, true);
		}

		private void DeinitializeGivenAwayPointer(Lifetime lifetimeToGiveAway, ValueMeta pointer, bool checkAliases)
		{
			if (pointer.VarData == null) return;

			if (checkAliases && pointer.VarData.AliasesExists)
			{
				AddLifetimeError("LT010", "Нельзя передавать владение ссылкой, у которой есть алиасы", pointer.Expr.Pos);
				return;
			}

			if (CheckLinkedVarsLifetimesError(lifetimeToGiveAway, pointer.VarData))
			{
				AddLifetimeError("LT011", "Попытка передать владение ссылкой, у которой есть связанные ссылки, в область с другим временем жизни", pointer.Expr.Pos);
				return;
			}

			if (!pointer.IsStrippedViaExchange) pointer.VarData.IsDestructed = true;

			CheckNecessaryOwnershipTransfer(lifetimeToGiveAway, pointer.VarData, pointer.Expr);
		}

		private void CheckNecessaryOwnershipTransfer(Lifetime lifetimeToGiveAway, VarMeta variable, Expression expr)
		{
			// если эта переменная есть в _necessaryOwnershipTransfers, значит к ней есть требование по отдаче лайфтайма
			// (например связка аргумента c return (arg1 >= return)). Проверяем что лайфтайм в которое одтается владение соответствует требованию
			if (_necessaryOwnershipTransfers.TryGetValue(variable, out var necessaryLifetime))
			{
				_necessaryOwnershipTransfers.Remove(variable);
				if (!CheckLifetimes(lifetimeToGiveAway, necessaryLifetime))
				{
					AddLifetimeError("LT015", "Время жизни целевой области меньше требуемого времени жизни значения.", expr.Pos);
				}
			}
		}

		private void DestructLifetimes(VarMeta? excludedVar = null)
		{
			var block = _currentBlocks.Peek();

			if (block.IsDestructed) return;
			block.IsDestructed = true;

			// Алгоритм уничтожения локальных значений в блоке:
			// 1) Собираем кандидатов в порядке, обратном созданию (LIFO/стековый порядок).
			//    Это базовое правило: объекты, созданные позже, должны разрушаться раньше,
			//    потому что они могут зависеть от более ранних.
			var pending = new List<ValueMeta>();
			for (int i = block.Vars.Count - 1; i >= 0; i--)
				pending.Add(block.Vars[i]);

			// Набор уже уничтоженных owner-значений (или их корней). Нужен не для самого
			// удаления, а чтобы понимать, какие алиасы уже "освобождены" вместе со своим владельцем.
			var destroyedOwners = new HashSet<VarMeta>();

			// 2) Делаем несколько проходов по pending. На каждом проходе удаляем только те
			//    значения, которые безопасно уничтожить прямо сейчас.
			//    "progress" фиксирует, удалось ли что-то удалить за проход; если за полный проход
			//    удалений не было, зависимостей по алиасам больше нет и можно перейти к fallback.
			bool progress = true;
			while (pending.Count > 0 && progress)
			{
				progress = false;
				for (int i = 0; i < pending.Count; i++)
				{
					var variable = pending[i];
					// excludedVar — значение, которое нельзя уничтожать в этом месте
					// (например, возвращаемое из функции значение).
					if (excludedVar != null && variable.VarData == excludedVar)
					{
						pending.RemoveAt(i);
						i--;
						progress = true;
						continue;
					}

					// 3) Ограничение по зависимостям алиасов:
					// если текущая переменная является владельцем и у неё есть живой алиас,
					// принадлежащий другому ещё не уничтоженному owner-объекту, то уничтожать
					// текущий owner нельзя — алиас может читать его память в своём деструкторе.
					// В этом случае откладываем переменную и пытаемся сначала уничтожить алиас.
					if (HasLiveOwnedAliases(variable, destroyedOwners, excludedVar))
						continue;

					ToDestructPointer(variable, false, destructInlineValues: true);

					// Фиксируем владельца как уничтоженного, чтобы его алиасы перестали блокировать
					// другие значения на следующих итерациях.
					if (variable.VarData != null)
					{
						destroyedOwners.Add(variable.VarData);
						if (variable.VarData.Name != null)
							_vars.Remove(variable.VarData.Name);
					}

					pending.RemoveAt(i);
					i--;
					progress = true;
				}
			}

			// 4) Fallback: если остались элементы, которые нельзя упорядочить только правилом выше
			// (например, цикл/нестандартная ситуация), уничтожаем их в уже накопленном LIFO-порядке,
			// кроме excludedVar. Это сохраняет детерминированность.
			foreach (var variable in pending)
			{
				if (excludedVar != null && variable.VarData == excludedVar) continue;
				ToDestructPointer(variable, false);

				if (variable.VarData?.Name != null)
					_vars.Remove(variable.VarData.Name);
			}
		}

		private static bool HasLiveOwnedAliases(ValueMeta value, HashSet<VarMeta> destroyedOwners, VarMeta? excludedVar)
		{
			var varData = value.VarData;
			// Нет метаданных/алиасов — зависимостей по алиасам нет.
			if (varData == null || !varData.AliasesExists) return false;

			foreach (var alias in varData.Aliases)
			{
				// Алиас, который исключён из разрушения (например return), не блокирует владельца.
				if (alias == excludedVar) continue;
				// Уже деинициализированный алиас безопасен.
				if (alias.IsDestructed) continue;
				// Алиас, чей owner (сам или родитель по Parent-цепочке) уже уничтожен,
				// тоже не считается живой блокирующей зависимостью.
				if (alias.IsOwnedByAny(destroyedOwners)) continue;
				// Иначе алиас ещё жив и потенциально будет читать owner при своём уничтожении,
				// значит owner уничтожать рано.
				return true;
			}

			return false;
		}

		private bool CheckLifetimes(Lifetime value, Lifetime target)
		{
			return value >= target;
		}

		private bool CheckLifetimes(VarMeta value, VarMeta target) => CheckLifetimes(value.Lifetime, target.Lifetime);

		private bool CheckByAliaseLifetimes(VarMeta varMeta, Lifetime toCompare, HashSet<VarMeta>? alreadyChecked = null!)
		{
			// TODO: а если тут каким то образом окажется varMeta, у которого Parent имеет другой Lifetime? Проверить че будет и возможно ли это
			alreadyChecked ??= new();
			alreadyChecked.Add(varMeta);

			foreach (var alise in varMeta.IsAliaseTo)
			{
				if (alise.Lifetime < toCompare) return false;
				if (!CheckByAliaseLifetimes(alise, toCompare, alreadyChecked))
					return false;
			}

			return true;
		}

		private bool CheckLinkedVarsLifetimesError(Lifetime lifetime, VarMeta varMeta)
		{
			if (!varMeta.LinkedVarsExists) return false;
			return varMeta.Lifetime != lifetime;
		}


		/// <summary>
		/// Определяет какой должен быть лайфтайм выражения, переданного в аргумент функции. Не самого аргумента, а именно выражения.
		/// То есть этот метод нужен для обработки кода, который вызывает функцию.
		/// </summary>
		/// <param name="rule">Распаршенный элемент lifetimes</param>
		/// <param name="instanceObjecteLifetime">Если функция метод класса, то здесь должен быть лайфтайм экземпляра объекта</param>
		/// <param name="returnValueLifetime">Лайфтайм выражения (перменная, поле класса), куда будет присвоено возвращаемое функцией значение</param>
		/// <returns></returns>
		private ArgHandlerRes ResolveLifetime(ArgLifetimeRule? rule, TransmissionMeta instanceObjecteLifetime, TransmissionMeta returnValueLifetime)
		{
			if (rule == null)
				return new(new TransmissionMeta(new Lifetime(_currentBlockNum + 1)), LinkType.NoExist, LinkType.NoExist);

			if (!instanceObjecteLifetime.IsNull && rule.LinkWithThis != LinkType.NoExist)
				return new(instanceObjecteLifetime, rule.LinkWithThis, LinkType.NoExist);

			if (!returnValueLifetime.IsNull && rule.LinkWithReturn != LinkType.NoExist)
				return new(returnValueLifetime, LinkType.NoExist, rule.LinkWithReturn);

			var res = new Lifetime(_currentBlockNum + 1)
			{
				IsFlipped = rule.IsFlipped
			};

			return new(new TransmissionMeta(res), rule.LinkWithThis, rule.LinkWithReturn);
		}

		private (Lifetime lifetime, bool connected) DefineArgumentLifetime(Argument argument, LifetimeDecl[] lifetimes)
		{
			var baseLifetime = IsBorrow(argument.Declaring) ? Lifetime.ForRefbArgument() : Lifetime.ForArgument();
			bool connected = false;

			var leftLifetime = lifetimes.FirstOrDefault(x => x.LeftKey.KeyType == LifetimeDecl.KeyType.Var && x.LeftKey.VarName == argument.Name);
			if (leftLifetime != null)
			{
				if (leftLifetime.RightKey.KeyType == LifetimeDecl.KeyType.This)
					baseLifetime.Connect(Lifetime.ForThis());
				else if (leftLifetime.RightKey.KeyType == LifetimeDecl.KeyType.Return)
					baseLifetime.Connect(Lifetime.ForReturn());

				connected = true;
			}

			var rightLifetime = lifetimes.FirstOrDefault(x => x.RightKey.KeyType == LifetimeDecl.KeyType.Var && x.RightKey.VarName == argument.Name);
			if (rightLifetime != null)
			{
				if (rightLifetime.LeftKey.KeyType == LifetimeDecl.KeyType.This)
					baseLifetime.Connect(Lifetime.ForThis());
				else if (rightLifetime.LeftKey.KeyType == LifetimeDecl.KeyType.Return)
					baseLifetime.Connect(Lifetime.ForReturn());

				connected = true;
			}

			return (baseLifetime, connected);
		}

		private Lifetime DefineReturnLifetime(LifetimeDecl[] lifetimes)
		{
			if (lifetimes.Any(x => x.LeftKey.KeyType == LifetimeDecl.KeyType.Return && x.RightKey.KeyType == LifetimeDecl.KeyType.This))
				return Lifetime.ForOuterArea();

			if (lifetimes.Any(x => x.LeftKey.KeyType == LifetimeDecl.KeyType.This && x.RightKey.KeyType == LifetimeDecl.KeyType.Return))
				return Lifetime.ForThis();

			return Lifetime.ForReturn();
		}

		private void ResolveLifetimeConstraints(VarMeta? varData, ReturnLifetimeRule? returnRule, List<Lifetime> resultLifetimeConstraints)
		{
			if (varData == null || returnRule == null) return;

			var lifetime = varData.Lifetime;
			if (returnRule.IsFlipped)
				lifetime.IsFlipped = true;

			resultLifetimeConstraints.Add(lifetime);
		}

		private void SetAliaseByLinkType(LinkType linkType, VarMeta fisrt, VarMeta second)
		{
			if (linkType == LinkType.MoreThanOrEqual)
			{
				fisrt.SetAliase(second);
			}
			else if (linkType == LinkType.LessThanOrEqual)
			{
				second.SetAliase(fisrt);
			}
			else
			{
				throw new NotImplementedException();
			}
		}

		private static int FindArgumentIndex(Argument[] arguments, string? name)
		{
			if (name == null) return -1;

			for (int i = 0; i < arguments.Length; i++)
			{
				if (arguments[i].Name == name)
					return i;
			}

			return -1;
		}

		/// <summary>
		/// За один проход по lifetimes собирает правило связи return - this (если есть)
		/// и массив правил для каждого аргумента из acceptedArguments (null, если правила нет).
		/// </summary>
		private (ReturnLifetimeRule? ReturnRule, ArgLifetimeRule?[] ArgRules) ParseLifetimes(Argument[] acceptedArguments, LifetimeDecl[] lifetimes)
		{
			ReturnLifetimeRule? returnRule = null;
			var argRules = new ArgLifetimeRule?[acceptedArguments.Length];

			foreach (var lifetime in lifetimes)
			{
				if (lifetime.LeftKey.KeyType == LifetimeDecl.KeyType.Return &&
					lifetime.RightKey.KeyType == LifetimeDecl.KeyType.This)
				{
					returnRule ??= new ReturnLifetimeRule(LinkType.MoreThanOrEqual, IsFlipped: true);
					continue;
				}

				if (lifetime.LeftKey.KeyType == LifetimeDecl.KeyType.This &&
					lifetime.RightKey.KeyType == LifetimeDecl.KeyType.Return)
				{
					returnRule ??= new ReturnLifetimeRule(LinkType.LessThanOrEqual, IsFlipped: false);
					continue;
				}

				if (lifetime.LeftKey.KeyType == LifetimeDecl.KeyType.Var)
				{
					int argIndex = FindArgumentIndex(acceptedArguments, lifetime.LeftKey.VarName);
					if (argIndex >= 0 && argRules[argIndex] == null)
					{
						argRules[argIndex] = ParseArgRule(lifetime.RightKey, isFlipped: false);
					}
				}

				if (lifetime.RightKey.KeyType == LifetimeDecl.KeyType.Var)
				{
					int argIndex = FindArgumentIndex(acceptedArguments, lifetime.RightKey.VarName);
					if (argIndex >= 0 && argRules[argIndex] == null)
					{
						argRules[argIndex] = ParseArgRule(lifetime.LeftKey, isFlipped: true);
					}
				}
			}

			return (returnRule, argRules);
		}

		private ArgLifetimeRule ParseArgRule(LifetimeDecl.Key targetKey, bool isFlipped)
		{
			LinkType linkType = isFlipped ? LinkType.LessThanOrEqual : LinkType.MoreThanOrEqual;

			bool linkWithThis = targetKey.KeyType == LifetimeDecl.KeyType.This;
			bool linkWithReturn = targetKey.KeyType == LifetimeDecl.KeyType.Return;

			if (linkWithThis && linkWithReturn)
				throw new NotImplementedException(); // TODO: потом это убрать, когда реализую связь сразу с несколькими параметрами

			return new ArgLifetimeRule(
				isFlipped,
				linkWithThis ? linkType : LinkType.NoExist,
				linkWithReturn ? linkType : LinkType.NoExist);
		}


		private bool NeedCheck(Expression expr) => NeedCheck(expr.ResultTypeSpec);

		private bool NeedCheck(TypeSpec typeSpec)
		{
			if (typeSpec.IsRef) return true;
			if (!typeSpec.Type.IsBaseType)
				return true; // Значимые типы, которые не являются базовыми тоже проверяем

			return false;
		}

		private bool IsOwning(Expression expr) => IsOwning(expr.ResultTypeSpec);

		private bool IsOwning(TypeSpec typeSpec) => typeSpec.IsOwner;

		/// <summary>
		/// Проверка для финального разрушения значения при выходе из области:
		/// помимо владеющих ссылок разрушаются владеющие встроенные массивы ссылок (refo[N] T)
		/// и встроенные массивы не-базовых значений (T[N], own T[N][M]).
		/// Заимствующие массивы (ref[N] T) не разрушают элементы.
		/// </summary>
		private bool ShouldDestruct(Expression expr)
		{
			var typeSpec = expr.ResultTypeSpec;
			if (IsOwning(typeSpec)) return true;
			if (typeSpec.Type.IsBaseType) return false;
			if (typeSpec.FisrtPhysicalQualifier is not ArrayQualifier) return false;

			// Пропускаем не-физические qualify (own) и размерности массива,
			// чтобы проверить qualify элементов: владеющие (refo) или встроенные значения.
			var qualifiers = typeSpec.Qualifiers;
			int index = 0;
			while (index < qualifiers.Length && !qualifiers[index].IsPhysical) index++;
			while (index < qualifiers.Length && qualifiers[index] is ArrayQualifier) index++;

			return index == qualifiers.Length || qualifiers[index] is OwnQualifier;
		}

		private bool IsBorrow(Expression expr) => IsBorrow(expr.ResultTypeSpec);
		private bool IsBorrow(TypeSpec typeSpec) => !typeSpec.IsOwner;

		public void ErrorLT002(PositionInSources pos)
		{
			AddLifetimeError("LT002", "Время жизни целевой области больше времени жизни передаваемого значения", pos);
		}
	}
}
