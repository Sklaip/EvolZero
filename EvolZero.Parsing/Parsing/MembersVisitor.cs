using Antlr4.Runtime;
using Antlr4.Runtime.Misc;
using EvolZero.Core;
using EvolZero.Core.MemebersModels;
using EvolZero.Core.Services;
using EvolZero.Parsing.Models;
using static CEvolParser;

namespace EvolZero.Parsing
{
	public class MembersVisitor : CEvolParserBaseVisitor<object?>
	{
		public string CurrentNameSpace { get; private set; } = null!;
		public Dictionary<string, ClassSignature> Classes = new();
		public Dictionary<string, List<FuncSignature>> SingleFunctions = new();
		public HashSet<string> Usings = new();

		private Dictionary<string, VariableSignature>? _currentClassVariables = null;
		private Dictionary<string, List<FuncSignature>>? _currentClassFunctions = null;
		private List<ConstructorSignature>? _currentClassConstructors = null;
		private List<DestructorSignature>? _currentClassDestructors = null;
		private readonly ErrorsBag _errorsBag;
		private readonly string _currentFile;

		public MembersVisitor(ErrorsBag errorsBag, string currentFile)
		{
			_errorsBag = errorsBag;
			_currentFile = currentFile;
		}

		public override object? VisitNamespaceDecl([NotNull] CEvolParser.NamespaceDeclContext context)
		{
			CurrentNameSpace = context.IDENTIFIER().GetText();
			if (CurrentNameSpace == null)
				throw new NotImplementedException();

			return VisitChildren(context);
		}

		public override object? VisitUsingDecl([NotNull] CEvolParser.UsingDeclContext context)
		{
			string name = context.IDENTIFIER().GetText();
			if (name == null) throw new NotImplementedException();

			Usings.Add(name);
			return VisitChildren(context);
		}

		public override object? VisitClassDecl([NotNull] CEvolParser.ClassDeclContext context)
		{
			_currentClassVariables = new();
			_currentClassFunctions = new();
			_currentClassConstructors = new();
			_currentClassDestructors = new();

			var typeName = context.IDENTIFIER().ToString();
			var fullTypeName = $"{CurrentNameSpace}.{typeName}";

			if (typeName == null) return null;

			if (Classes.ContainsKey(fullTypeName))
			{
				_errorsBag.AddError(
					"Semantic", "M001", $"Класс {fullTypeName} уже существует.", GetPosition(context));

			}

			foreach (var fieldDecl in context.fieldDecl())
			{
				Visit(fieldDecl);
			}

			foreach (var funcDecl in context.functionDecl())
			{
				Visit(funcDecl);
			}

			foreach (var funcDecl in context.abstractFunctionDecl())
			{
				Visit(funcDecl);
			}

			foreach (var funcDecl in context.constructorDecl())
			{
				Visit(funcDecl);
			}

			foreach (var dtorDecl in context.desctructorDecl())
			{
				Visit(dtorDecl);
			}

			List<string> genericsParams = new();
			if (context.genericSpec() != null)
			{
				foreach (var genericParam in context.genericSpec().typeSpec())
				{
					// TODO: тут проверять чтобы никаких лишних кваллификтаоров не написали
					string? name = genericParam.IDENTIFIER()?.ToString();
					if (name == null) throw new NotImplementedException();
					genericsParams.Add(name);
				}
			}

			var currentClassDesc = new ClassSignature(fullTypeName, _currentClassConstructors,
				_currentClassDestructors, _currentClassFunctions, _currentClassVariables, genericsParams);
			Classes[fullTypeName] = currentClassDesc;

			_currentClassVariables = null;
			_currentClassFunctions = null;
			_currentClassConstructors = null;
			_currentClassDestructors = null;

			return null;
		}

		public override object? VisitFieldDecl([NotNull] CEvolParser.FieldDeclContext context)
		{
			ValidateNoUnsafeModifier(context.extraModifier(), "поля");

			var fieldName = context.IDENTIFIER().ToString();
			if (fieldName == null || _currentClassVariables.ContainsKey(fieldName))
				throw new NotImplementedException();

			var fieldSpec = ParseTypeSpec(context.typeSpec());

			AccessModifier access = ParsingCommon.ParseAccessModifier(context.accessModifier(), isClassMember: true);

			var desc = new VariableSignature(fieldName, fieldSpec, access);
			_currentClassVariables.Add(fieldName, desc);

			return null;
		}

		public override object? VisitFunctionDecl([NotNull] CEvolParser.FunctionDeclContext context)
		{
			var prms = context.@params();

			List<(TypeDeclaring Type, string Name)>? parameters = null;

			if (prms != null)
			{
				parameters = ParseParams(prms);
			}

			TypeDeclaring typeSpec = ParseTypeSpec(context.typeSpec());
			string? funcName = context.IDENTIFIER().ToString();
			if (funcName == null) throw new NotImplementedException();

			var funcsList = _currentClassFunctions ?? SingleFunctions;

			AccessModifier access = ParsingCommon.ParseAccessModifier(context.accessModifier(), _currentClassFunctions != null);

			if (!funcsList.TryGetValue(funcName, out List<FuncSignature>? functions))
			{
				functions = new();
				funcsList[funcName] = functions;
			}

			string[] modifiers = context.extraModifier()?.Select(x => x?.GetText() ?? "").ToArray() ?? [];

			var lifetimesContext = context.lifetimesDecl();
			bool isMethod = _currentClassFunctions != null;
			bool isVoid = typeSpec.TypeName == "void" && typeSpec.Qualifiers.Length == 0;
			List<LifetimeDecl>? lifetimes = ParseAndValidateLifetimes(lifetimesContext, parameters, allowThis: isMethod, allowReturn: !isVoid);

			functions.Add(new FuncSignature(funcName, typeSpec, parameters, modifiers, access, lifetimes, GetPosition(context)));

			return null;
		}

		public override object? VisitAbstractFunctionDecl([NotNull] CEvolParser.AbstractFunctionDeclContext context)
		{
			var prms = context.@params();

			List<(TypeDeclaring Type, string Name)>? parameters = null;

			if (prms != null)
			{
				parameters = ParseParams(prms);
			}

			TypeDeclaring typeSpec = ParseTypeSpec(context.typeSpec());
			string? funcName = context.IDENTIFIER().ToString();
			if (funcName == null) throw new NotImplementedException();

			string[] modifers = context.extraModifier()?.Select(x => x?.GetText() ?? "").ToArray() ?? [];

			if (!modifers.Contains("extern")) throw new NotImplementedException();

			var funcsList = _currentClassFunctions ?? SingleFunctions;

			AccessModifier access = ParsingCommon.ParseAccessModifier(context.accessModifier(), _currentClassFunctions != null);

			if (!funcsList.TryGetValue(funcName, out List<FuncSignature>? functions))
			{
				functions = new();
				funcsList[funcName] = functions;
			}

			functions.Add(new FuncSignature(funcName, typeSpec, parameters, modifers, access, [], GetPosition(context)));

			return null;
		}

		public override object? VisitConstructorDecl([NotNull] CEvolParser.ConstructorDeclContext context)
		{
			var prms = context.@params();

			List<(TypeDeclaring Type, string Name)>? parameters = null;

			if (prms != null)
			{
				parameters = ParseParams(prms);
			}

			string[] modifiers = context.extraModifier()?.Select(x => x?.GetText() ?? "").ToArray() ?? [];

			if (_currentClassConstructors == null) throw new NotImplementedException();

			AccessModifier access = ParsingCommon.ParseAccessModifier(context.accessModifier(), isClassMember: true);

			List<LifetimeDecl>? lifetimes = ParseAndValidateLifetimes(context.lifetimesDecl(), parameters, allowThis: true, allowReturn: false);

			_currentClassConstructors.Add(new ConstructorSignature(parameters, modifiers, access, lifetimes, GetPosition(context)));

			return null;
		}

		public override object? VisitDesctructorDecl([NotNull] DesctructorDeclContext context)
		{
			string[] modifiers = context.extraModifier()?.Select(x => x?.GetText() ?? "").ToArray() ?? [];

			if (_currentClassDestructors == null) throw new NotImplementedException();

			AccessModifier access = ParsingCommon.ParseAccessModifier(context.accessModifier(), isClassMember: true);

			_currentClassDestructors.Add(new DestructorSignature(modifiers, access, GetPosition(context)));

			return null;
		}

		public List<LifetimeDecl>? ParseLifetimesDecl(LifetimesDeclContext? context)
		{
			return ParseAndValidateLifetimes(context, null, allowThis: true, allowReturn: true);
		}

		public List<LifetimeDecl>? ParseAndValidateLifetimes(LifetimesDeclContext? context, List<(TypeDeclaring Type, string Name)>? parameters, bool allowThis, bool allowReturn)
		{
			if (context == null) return null;

			var res = new List<LifetimeDecl>();
			var lifetimes = context?.lifetimesArgs()?.lifetimeDecl();
			if (lifetimes == null) return res;

			var seen = new HashSet<string>();
			var seenReverse = new HashSet<string>();

			foreach (var lifetime in lifetimes)
			{
				var leftCtx = lifetime.lifetimeMember(0);
				var rightCtx = lifetime.lifetimeMember(1);

				if (leftCtx == null || rightCtx == null) throw new NotImplementedException();

				var left = ParseLifetimeMember(leftCtx);
				var right = ParseLifetimeMember(rightCtx);
				var pos = GetPosition(lifetime);

				bool invalid = false;
				if (left.KeyType == LifetimeDecl.KeyType.Var && (parameters == null || !parameters.Any(p => p.Name == left.VarName)))
				{
					_errorsBag.AddError("Semantic", "M006", $"Неизвестный аргумент '{left.VarName}' в объявлении lifetimes", pos);
					invalid = true;
				}
				if (right.KeyType == LifetimeDecl.KeyType.Var && (parameters == null || !parameters.Any(p => p.Name == right.VarName)))
				{
					_errorsBag.AddError("Semantic", "M006", $"Неизвестный аргумент '{right.VarName}' в объявлении lifetimes", pos);
					invalid = true;
				}

				if (!allowThis && (left.KeyType == LifetimeDecl.KeyType.This || right.KeyType == LifetimeDecl.KeyType.This))
				{
					_errorsBag.AddError("Semantic", "M008", "Связь с 'this' допустима только в методах/конструкторах класса", pos);
					invalid = true;
				}

				if (!allowReturn && (left.KeyType == LifetimeDecl.KeyType.Return || right.KeyType == LifetimeDecl.KeyType.Return))
				{
					_errorsBag.AddError("Semantic", "M009", "Связь с 'return' недопустима для void-функций/методов и конструкторов", pos);
					invalid = true;
				}

				if (invalid) continue;

				string leftKey = KeyToString(left);
				string rightKey = KeyToString(right);
				string pair = leftKey + ">=" + rightKey;
				string reverse = rightKey + ">=" + leftKey;

				if (leftKey == rightKey)
				{
					_errorsBag.AddError("Semantic", "M007", $"Некорректное условие lifetimes: '{leftKey} >= {rightKey}' (самоссылка)", pos);
					continue;
				}

				if (seen.Contains(pair) || seenReverse.Contains(pair))
				{
					_errorsBag.AddError("Semantic", "M007", $"Дублирующееся условие lifetimes: '{leftKey} >= {rightKey}'", pos);
					continue;
				}

				if (seen.Contains(reverse) || seenReverse.Contains(reverse))
				{
					_errorsBag.AddError("Semantic", "M007", $"Противоречивое условие lifetimes: '{leftKey} >= {rightKey}' конфликтует с '{rightKey} >= {leftKey}'", pos);
					continue;
				}

				seen.Add(pair);
				seenReverse.Add(reverse);
				res.Add(new LifetimeDecl(left, right));
			}

			return res;
		}

		private static string KeyToString(LifetimeDecl.Key key)
		{
			return key.KeyType switch
			{
				LifetimeDecl.KeyType.Return => "return",
				LifetimeDecl.KeyType.This => "this",
				LifetimeDecl.KeyType.Var => key.VarName ?? string.Empty,
				_ => "?"
			};
		}

		public LifetimeDecl.Key ParseLifetimeMember(LifetimeMemberContext context)
		{
			if (context.RETURN() != null)
				return new LifetimeDecl.Key(LifetimeDecl.KeyType.Return, null);

			if (context.THIS() != null)
				return new LifetimeDecl.Key(LifetimeDecl.KeyType.This, null);

			var varName = context.IDENTIFIER().GetText();
			if (varName == null)
				throw new NotImplementedException();

			return new LifetimeDecl.Key(LifetimeDecl.KeyType.Var, varName);
		}

		private List<(TypeDeclaring Type, string Name)> ParseParams([NotNull] CEvolParser.ParamsContext context)
		{
			var parameters = new List<(TypeDeclaring Type, string Name)>();

			int count = context.typeSpec().Length;

			for (int i = 0; i < count; i++)
			{
				TypeDeclaring paramDecl = ParseTypeSpec(context.typeSpec(i));
				string paramName = context.IDENTIFIER(i).GetText();

				parameters.Add((paramDecl, paramName));
			}

			return parameters;
		}

		private TypeDeclaring ParseTypeSpec([NotNull] CEvolParser.TypeSpecContext context)
		{
			var typeName = context.IDENTIFIER().GetText();
			if (string.IsNullOrEmpty(typeName))
				throw new NotImplementedException();

			var qualifiers = ParsingCommon.ParseQualifiers(context);

			var genericSpec = context.genericSpec();
			TypeDeclaring[] configuredGenericParams = genericSpec == null
				? []
				: genericSpec.typeSpec().Select(ParseTypeSpec).ToArray();

			return new TypeDeclaring(typeName, qualifiers.ToArray(), [], configuredGenericParams);
		}

		private void ValidateNoUnsafeModifier(CEvolParser.ExtraModifierContext[]? modifiers, string declarationName)
		{
			if (modifiers == null) return;

			foreach (var modifier in modifiers)
			{
				if (modifier.GetText() != "unsafe") continue;

				_errorsBag.AddError("Semantic", "M010",
					$"Модификатор 'unsafe' недопустим для {declarationName}.", GetPosition(modifier));
			}
		}

		private PositionInSources GetPosition(ParserRuleContext context)
		{
			var pos = context.Start;
			return new PositionInSources(_currentFile, pos.Line, pos.Column, pos.StopIndex);
		}

	}
}
