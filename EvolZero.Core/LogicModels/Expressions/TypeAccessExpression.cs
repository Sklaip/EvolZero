using EvolZero.Core.MemebersModels;

namespace EvolZero.Core.LogicModels.Expressions
{
	public class TypeAccessExpression : Expression
	{
		public readonly TypeDesc AccessedType;

		public TypeAccessExpression(TypeDesc accessedType, TypeDesc voidType, PositionInSources pos)
			: base(new TypeSpec(voidType), pos)
		{
			AccessedType = accessedType;
		}
	}
}
