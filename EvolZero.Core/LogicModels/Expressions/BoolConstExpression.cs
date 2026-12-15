using EvolZero.Core.MemebersModels;

namespace EvolZero.Core.LogicModels.Expressions
{
	public class BoolConstExpression : ConstOperationExpression<bool>
	{
		public BoolConstExpression(TypeSpec typeSpec, bool value, PositionInSources pos)
			: base(typeSpec, BaseTypes.Bool, value, pos)
		{
		}
	}
}
