using EvolZero.Core.MemebersModels;

namespace EvolZero.Core.LogicModels.Expressions
{
	public class PointerDereferenceExpression : Expression
	{
		public readonly Expression Target;

		public PointerDereferenceExpression(Expression target, PositionInSources pos) : base(target.ResultTypeSpec.MakeNoOwn().MakeNoRef(), pos)
		{
			Target = target;
		}
	}
}
