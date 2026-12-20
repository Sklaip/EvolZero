using EvolZero.Core.MemebersModels;

namespace EvolZero.Core.LogicModels.Expressions
{
	public class TypeAccessExpression : Expression
	{
		public readonly TypeSpec AccessedType;

		public TypeAccessExpression(TypeSpec accessedType, TypeDesc voidType, PositionInSources pos)
			: base(new TypeSpec(voidType), pos)
		{
			AccessedType = accessedType;
		}
	}
}
