namespace EvolZero.Core.Analysis.Semantic
{
	public struct Lifetime
	{
		private int _lifetimeNum; // Чем меньше LifetimeNum (номер лайфтайма), тем больше время жизни
		private int _connectCode;
		private CompareType _connectCompareType = CompareType.MoreThan;
		public bool IsUndefined => _lifetimeNum == int.MinValue;
		public bool IsNegative => _lifetimeNum  < 0;

		public static Lifetime ForGlobal() => new Lifetime(int.MinValue + 1);
		public static Lifetime ForThis() => new Lifetime(-1) { _connectCode = 0 };
		public static Lifetime ForReturn() => new Lifetime(int.MinValue) { _connectCode = 1 };
		public static Lifetime ForArgument() => new Lifetime(0);
		public static Lifetime ForRefbArgument() => new Lifetime(-2);
		public static Lifetime Undefined() => new Lifetime();

		public enum CompareType
		{
			MoreThan,
			LessThan
		}

		public Lifetime()
		{
			_lifetimeNum = int.MinValue;
			_connectCode = -1;
		}

		public Lifetime(int lifetimeNum)
		{
			_lifetimeNum = lifetimeNum;
			_connectCode = -1;
		}

		public void Connect(Lifetime forConnect, CompareType connectType)
		{
			_connectCode = forConnect._connectCode;
			_connectCompareType = connectType;
		}

		private static bool Connected(Lifetime a, Lifetime b) => a._connectCode != -1 && a._connectCode == b._connectCode;

		public static bool operator <=(Lifetime a, Lifetime b)
		{
			if (Connected(a, b)) 
				return a._connectCompareType == CompareType.LessThan || a._lifetimeNum == b._lifetimeNum;

			if (a.IsUndefined || b.IsUndefined) return false;
			if (a.IsNegative && b.IsNegative) return false;

			return a._lifetimeNum >= b._lifetimeNum;
		}

		public static bool operator >=(Lifetime a, Lifetime b)
		{
			if (Connected(a, b)) 
				return a._connectCompareType == CompareType.MoreThan || a._lifetimeNum == b._lifetimeNum; 

			if (a.IsUndefined || b.IsUndefined) return false;
			if (a.IsNegative && b.IsNegative) return false;

			return a._lifetimeNum <= b._lifetimeNum;
		}

		public static bool operator <(Lifetime a, Lifetime b) => !(a >= b);
		public static bool operator >(Lifetime a, Lifetime b) => !(a <= b);

		public static bool operator ==(Lifetime a, Lifetime b)
		{
			if (Connected(a, b)) return true;
			if (a.IsUndefined || b.IsUndefined) return false;
			if (a.IsNegative && b.IsNegative) return false;

			return a._lifetimeNum == b._lifetimeNum;
		}

		public static bool operator !=(Lifetime a, Lifetime b)
		{
			if (Connected(a, b)) return false;
			if (a.IsUndefined || b.IsUndefined) return true;
			if (a.IsNegative && b.IsNegative) return true;

			return a._lifetimeNum != b._lifetimeNum;
		}
	}
}
