using EvolZero.Core.LogicModels.Statements;
using EvolZero.Core.MemebersModels;
using System;
using System.Collections.Generic;
using System.Text;

namespace EvolZero.Core.Analysis.Semantic
{
	public class BasicSemanticsValidator
	{
		public const string COMPILATION_LAYER = "BasicSemanticsValidator";

		private readonly MembersFinder _membersFinder;
		private readonly TypeAnalyzer _typeAnalyzer;
		private readonly ErrorsBag _errorsBag;

		public BasicSemanticsValidator(MembersFinder membersFinder, TypeAnalyzer typeAnalyzer, ErrorsBag errorsBag)
		{
			_membersFinder = membersFinder;
			_typeAnalyzer = typeAnalyzer;
			_errorsBag = errorsBag;
		}

		public MethodDesc? LoadMethodDesc(ClassStatement currentClass, string funcName, 
			List<(TypeSpec Type, string Name)> parameters, PositionInSources pos)
		{
			MethodDesc? methodDesc = null;

			_membersFinder.SetCurrentType(currentClass.TypeDesc);

			var functions = _membersFinder.FindMethod(currentClass.TypeDesc, funcName);
			if (functions == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "A function with that name was not found", pos);
				return null;
			}

			methodDesc = _typeAnalyzer.FindSuitableFunction(functions, parameters.Select(x => x.Type), null, out _);

			_membersFinder.ClearCurrentType();

			if (methodDesc == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "Function overload with specified arguments could not be found", pos);
			}

			return methodDesc;
		}

		public FuncDesc? LoadFuncDesc(string funcName, List<(TypeSpec Type, string Name)> parameters, PositionInSources pos)
		{
			FuncDesc? funcDesc = null;
			var functions = _membersFinder.FindFunction(funcName);
			if (functions == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "A function with that name was not found", pos);
				return null;
			}

			funcDesc = _typeAnalyzer.FindSuitableFunction(functions, parameters.Select(x => x.Type), null, out _);

			if (funcDesc == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "Function overload with specified arguments could not be found", pos);
				return null;
			}

			return funcDesc;
		}
	}
}
