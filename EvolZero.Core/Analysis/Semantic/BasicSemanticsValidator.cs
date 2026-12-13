using EvolZero.Core.LogicModels.Expressions;
using EvolZero.Core.LogicModels.Statements;
using EvolZero.Core.MemebersModels;
using System;
using System.Collections.Generic;
using System.Text;
using System.Xml.Linq;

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

		public ConstructorDesc? LoadConstructorDesc(ClassStatement? currentClass,  List<(TypeSpec Type, string Name)> parameters, PositionInSources pos)
		{
			ConstructorDesc? ctorDesc = null;
			if (currentClass == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "Declaring a constructor outside of a class is not allowed", pos);
				return null;
			}

			var constructors = _membersFinder.FindConstructors(currentClass.TypeDesc);

			ctorDesc = _typeAnalyzer.FindSuitableConstructor(null, constructors, parameters.Select(x => x.Type));

			if (ctorDesc == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "Constructor with specified arguments could not be found", pos);
			}

			return ctorDesc;
		}

		public DestructorDesc? LoadDestructorDesc(ClassStatement? currentClass,  PositionInSources pos)
		{
			DestructorDesc? dtorDesc = null;

			if (currentClass == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "Declaring a constructor outside of a class is not allowed", pos);
				return null;
			}

			var destructors = _membersFinder.FindDesctructors(currentClass.TypeDesc);
			dtorDesc = _typeAnalyzer.FindSuitableDestructor(null, destructors);

			if (dtorDesc == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "Destructor with specified arguments could not be found", pos);
			}

			return dtorDesc;
		}

		public void HandleIfStatementArgument(Expression condition, PositionInSources pos)
		{
			if (condition.ResultTypeSpec.Type != TypeNameToTypeDesc("bool"))
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "The expression passed to 'if' must be of type bool", pos);
			}
		}

		public IfStatement? HandleIfElseStatement(Statement ifStatement, Expression condition, PositionInSources pos)
		{
			var parent = ifStatement as IfStatement;
			if (parent == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "Блок else if должен соответствовать блоку if", pos);
			}

			if (condition.ResultTypeSpec.Type != TypeNameToTypeDesc("bool"))
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "The expression passed to 'if' must be of type bool", pos);
			}

			return parent;
		}

		public IfStatement? HandleElseStatement(Statement ifStatement, PositionInSources pos)
		{
			var parent = ifStatement as IfStatement;
			if (parent == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "Блок else if должен соответствовать блоку if", pos);
			}

			if (parent?.ElseStatement != null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "Блоку if должен соответствовать один блок else", pos);
			}

			return parent;
		}

		public void HandleWhileStatementArgument(Expression condition, PositionInSources pos)
		{
			if (condition.ResultTypeSpec.Type != TypeNameToTypeDesc("bool"))
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "The expression passed to 'while' must be of type bool", pos);
			}
		}

		public bool CheeckNeedCastReturnResult(IFunctionalBlockStatement functionalBlock, Expression returnResult, PositionInSources pos)
		{
			bool needCast = false;
			if (!_typeAnalyzer.CheckTypeMatching(functionalBlock.ReturnType, returnResult.ResultTypeSpec, out needCast))
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "Invalid return type", pos);
			}

			return needCast;
		}

		public FuncDesc? LoadFuncDescToCall(string name, Expression[] arguments, ClassStatement? currentClass, 
			out TypeSpec?[] argumentsCasts, PositionInSources pos)
		{
			argumentsCasts = null;

			// TODO: внутри класса при вызове метода выдавать ошибку если сигнатура вызываемого метода пересекается с сигнатурой какой-то внешней функции
			var functions = _membersFinder.FindFunction(name);
			if (functions == null)
			{
				if (currentClass == null)
				{
					_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", $"Функция с именем {name} не существует в данном контексте.", pos);
				}

				return null;
			}

			FuncDesc? funcDesc = _typeAnalyzer.FindSuitableFunction(functions, arguments.Select(x => x.ResultTypeSpec), null, out argumentsCasts);

			if (funcDesc == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", $"Отсутствует перегрузка функции {name} с требуемыми аргументами.", pos);
			}

			return funcDesc;
		}

		public MethodDesc? LoadMethodDescToCall(string name, Expression instanceGetting, Expression[] args,
			out TypeSpec?[] argumentsCasts, PositionInSources pos)
		{
			argumentsCasts = [];

			// TODO: проверить instanceGetting на валидность
			var funcs = _membersFinder.FindMethod(instanceGetting.ResultTypeSpec.Type, name);
			if (funcs == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB",
					$"Метод класса {instanceGetting.ResultTypeSpec.Type.Name} с именем {name} не существует в данном контексте.", pos);
				return null;
			}

			var funcDesc = _typeAnalyzer.FindSuitableFunction(funcs, args.Select(x => x.ResultTypeSpec),
				instanceGetting.ResultTypeSpec, out argumentsCasts);

			if (funcDesc == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB",
					$"У класса {instanceGetting.ResultTypeSpec.Type.Name} отсутствует перегрузка метода {name} с требуемыми аргументами.", pos);
			}

			return funcDesc;
		}

		public ConstructorDesc? LoadConstructorDescToCall(TypeSpec typeSpec, Expression[] args, out TypeSpec?[] argumentsCasts, PositionInSources pos)
		{
			ConstructorDesc? ctorDesc = null;
			var constructors = _membersFinder.FindConstructors(typeSpec.Type);

			ctorDesc = _typeAnalyzer.FindSuitableConstructor(typeSpec, constructors, args.Select(x => x.ResultTypeSpec), out argumentsCasts);

			if (ctorDesc == null)
			{
				_errorsBag.AddError(COMPILATION_LAYER, "DOLBAEB", "Constructor with specified arguments could not be found", pos);
			}

			return ctorDesc;
		}

		private TypeDesc TypeNameToTypeDesc(string typeName)
		{
			return _membersFinder.FindType(typeName);
		}
	}
}
