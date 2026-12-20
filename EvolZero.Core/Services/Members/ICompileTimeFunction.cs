using EvolZero.Core.LogicModels.Expressions;
using EvolZero.Core.MemebersModels;

namespace EvolZero.Core.Services.Members
{
	public interface ICompileTimeFunction
	{
		bool ValidateCall(IEnumerable<Expression> input);
		Expression Compile(IEnumerable<Expression> input, TypeSpec[]? configuredGenericsParams);
	}
}
