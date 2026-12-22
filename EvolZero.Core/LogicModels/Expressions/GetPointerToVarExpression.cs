using EvolZero.Core.MemebersModels;

namespace EvolZero.Core.LogicModels.Expressions
{
	public class GetPointerToVarExpression : Expression
	{
		public readonly Expression Variable;
		public readonly bool IsOwner;

		public GetPointerToVarExpression(Expression variable, bool isOwner, PositionInSources pos)
			: base(PointerTypeSpec(variable.ResultTypeSpec, isOwner), pos)
		{
			Variable = variable;
			IsOwner = isOwner;
		}

		private static TypeSpec PointerTypeSpec(TypeSpec typeScec, bool isOwner)
		{
			typeScec = typeScec.MakeNoOwn();

			if (isOwner)
			{
				return new TypeSpec(typeScec.Type, [Qualifier.Owner, Qualifier.Reference, .. typeScec.Qualifiers], typeScec.ConfiguredGenericParams);
			}

			return new TypeSpec(typeScec.Type, [Qualifier.Reference, .. typeScec.Qualifiers], typeScec.ConfiguredGenericParams);
		}
	}
}
