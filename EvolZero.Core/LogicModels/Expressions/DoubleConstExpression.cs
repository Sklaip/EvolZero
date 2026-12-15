using EvolZero.Core.MemebersModels;

namespace EvolZero.Core.LogicModels.Expressions
{
	public class DoubleConstExpression : ConstOperationExpression<double>
	{
		public DoubleConstExpression(TypeSpec typeSpec, double value, PositionInSources pos)
			: base(typeSpec, BaseTypes.Double, value, pos)
		{
		}
	}
}
