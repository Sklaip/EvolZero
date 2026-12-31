using EvolZero.Core.Analysis.Semantic;
using EvolZero.Core.LogicModels;
using EvolZero.Core.LogicModels.Expressions;
using EvolZero.Core.LogicModels.Statements;
using EvolZero.Core.MemebersModels;
using EvolZero.Core.Services;

namespace EvolZero.Core.Analysis
{
    public class LiftimesConsumer : ILifitemesBypassConsumer
    {
        class ConditionBlock(IfStatement statement)
        {
            public IfStatement Statement = statement;
            public List<(Expression refExpr, VarMeta? Var, Statement SubStatement)> GivenRefs = new();
            public Statement CurrentSubStatement;
        }

        private readonly Stack<ConditionBlock> _blocks = new();
        private readonly MembersFinder _membersFinder;
		private readonly MembersRefsManager _refsManager;

		public LiftimesConsumer(MembersFinder membersFinder, MembersRefsManager refsManager)
        {
            _membersFinder = membersFinder;
			_refsManager = refsManager;
		}

        public void EnterToIfStatement(IfStatement statement)
        {
            _blocks.Push(new ConditionBlock(statement));
        }

        public void ExitFromIfStatement(IfStatement statement)
        {
            var condBlock = _blocks.Pop();

            if (condBlock.GivenRefs.Count == 0) return;

            // Ветки конструкции if/else-if/else: тело if лежит в самом statement,
            // у else-if — отдельные IfStatement из ElseIfStatements, у else — свой блок.
            var branches = new List<Statement> { statement };
            branches.AddRange(statement.ElseIfStatements);
            if (statement.ElseStatement == null)
                statement.ElseStatement = new BlockStatement(new List<ILogicModel>(), statement.Pos);
            branches.Add(statement.ElseStatement);

            // Группируем отдачи владения по переменной: выражения из разных веток —
            // разные узлы AST, а VarMeta для одной переменной всегда один и тот же инстанс.
            // Для записей без VarMeta идентичностью служит само выражение.
            var groups = condBlock.GivenRefs.GroupBy(g => (object?)g.Var ?? g.refExpr);

            foreach (var group in groups)
            {
                // Ветки, которые сами отдали владение этой переменной, очистку не получают:
                // объект уже переехал в другое место (или его удалит получатель владения).
                var gaveAwayIn = group.Select(g => g.SubStatement).ToHashSet();
                var destructExpr = group.First().refExpr;

                foreach (var branch in branches)
                {
                    if (gaveAwayIn.Contains(branch)) continue;
                    var destructCode = GetDestructionCode(destructExpr);
                    if (destructCode != null) branch.AddLogicModel(destructCode);
                }
            }
        }

        public void HandleConditionSubStatement(Statement statement)
        {
            var currentIf = _blocks.Peek();
            currentIf.CurrentSubStatement = statement;
        }

        public void GiveAwayOwnership(Expression expr, VarMeta? var, bool refersToCurrentBlock)
        {
            if(!expr.ResultTypeSpec.IsRef) return;
            if (!_blocks.TryPeek(out var currentIf) || refersToCurrentBlock) return;
            currentIf.GivenRefs.Add((expr, var, currentIf.CurrentSubStatement));
        }

        public ILogicModel? PointerLifetimeEnd(Expression pointerExpr)
        {
            var currentType = pointerExpr.ResultTypeSpec;
            if (currentType.Type.IsBaseType)
            {
                return currentType.IsRef
                    ? new DestructPointerExpression(pointerExpr) // TODO: emitter потом просто повторно въебет этот Statement (если например это был new), поэтому нужно сохранять в какую-нибудь анонимную ссылку
                    : null;
            }

            return GetDestructionCode(pointerExpr);
        }

        public List<ILogicModel> HandleDestructor(TypeDesc typeDesc, DestructorStatement destructorStatement)
        {
            var pos = destructorStatement.Pos;
            var result = new List<ILogicModel>();

            foreach (var field in typeDesc.Variables.Values)
            {
                if (field.Declaring.IsRef && field.Declaring.IsOwner && !field.Declaring.Type.IsBaseType)
                {
                    var thisGetting = new PointerDereferenceExpression(new AppealToThisExpression(typeDesc, pos), pos);
                    Expression fieldAccess = new StructureFieldAccessExpression(field, thisGetting, field.Declaring, true, pos);

                    var fieldDestructCode = GetDestructionCode(fieldAccess);
                    if (fieldDestructCode != null) result.Add(fieldDestructCode);
                }
            }

            // Освобождение памяти самого объекта выполняется на месте разрушения
            // (только для владеющих heap-указателей), а не в теле деструктора:
            // деструктор может вызываться и для встроенных значений (ячеек массива).
            return result;
        }


        private ILogicModel? GetDestructionCode(Expression expr, bool isFirst = true)
        {
            var currentType = expr.ResultTypeSpec;
            if (currentType.Type.IsBaseType) throw new NotImplementedException();

            bool hasDestructor = currentType.Type.Destructors.Count > 0;

            if (!currentType.PhysicalQualifiersExists)
            {
                // Встроенное значение (в том числе с квалификатором own) простого типа
                // не требует разрушения.
                if (!hasDestructor) return null;

                var typeDestructor = currentType.Type.Destructors.First();
				_refsManager.AddFuncIfGeneric(typeDestructor, currentType);
				return new CallDestructorExpression(new GetPointerToVarExpression(expr, true, expr.Pos), typeDestructor, expr.Pos);
            }

            if (currentType.IsRef)
            {
				// проверяем что это простая ссылка, то есть просто ссылка на тип, то тогда прямо так отпрвляем в деструктор
                var innerType = currentType.MakeNoRef();
                if (!innerType.PhysicalQualifiersExists)
                {
                    if (!hasDestructor)
                    {
                        // У простого типа нет деструктора: освобождаем память напрямую через free.
                        return currentType.IsOwner ? new DestructPointerExpression(expr) : null;
                    }

                    var typeDestructor = currentType.Type.Destructors.First();
					_refsManager.AddFuncIfGeneric(typeDestructor, currentType);
                    var callDestructor = new CallDestructorExpression(expr, typeDestructor, expr.Pos);
                    if (!currentType.IsOwner) return callDestructor;

                    var owningStatements = new List<ILogicModel> { callDestructor, new DestructPointerExpression(expr) };
                    return new BlockStatement(owningStatements, expr.Pos);
                }

				// если это че-то сложное, вроде массива, то сначала разыменовываем, а потом генерируем код уничтожения
                var contentDestructCode = GetDestructionCode(new PointerDereferenceExpression(expr, expr.Pos), false);

                // После разрушения содержимого освобождаем сам указатель,
                // независимо от того, есть ли у элементного типа деструктор.
                var statements = new List<ILogicModel>();
                var destructionBlock = new BlockStatement(statements, expr.Pos);
                if (contentDestructCode != null) statements.Add(contentDestructCode);
                if (currentType.IsOwner) statements.Add(new DestructPointerExpression(expr));

                return destructionBlock;
            }

            if (currentType.IsArray && currentType.FisrtPhysicalQualifier is ArrayQualifier arrayQualifier)
            {
                var statements = new List<ILogicModel>();
                var destructionBlock = new BlockStatement(statements, expr.Pos);

                ulong arraySize = arrayQualifier.Size;
                for (ulong i = 0; i < arraySize; i++)
                {
                    var indexGetting = new NumConstExpression(new TypeSpec(_membersFinder.IntType), BaseTypes.Int, i, expr.Pos); // TODO: я тут в номер индекса передаю int. Надо учитывать что в теории инта может не хватить, ноаврное надо проверять число и если че делать лонг
                    var cellDestructCode = GetDestructionCode(new ArrayCellAccessExpression(expr, indexGetting, expr.Pos), false);
                    if (cellDestructCode != null) statements.Add(cellDestructCode);
                }

                return destructionBlock;
            }

            throw new NotImplementedException();
        }


    }
}
