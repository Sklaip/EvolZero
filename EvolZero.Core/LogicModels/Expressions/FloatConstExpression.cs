using EvolZero.Core.MemebersModels;

namespace EvolZero.Core.LogicModels.Expressions
{
	public class FloatConstExpression : ConstOperationExpression<double>
	{
		public FloatConstExpression(TypeSpec resultTypeSpec, BaseTypes floatType, double value, PositionInSources pos)
			: base(resultTypeSpec, floatType, value, pos)
		{
		}
	}
}
