namespace EvolZero.Core.Analysis.Semantic
{
	public struct Lifetime
	{
		private int _lifetimeNum; // Чем меньше LifetimeNum (номер лайфтайма), тем больше время жизни
		private int _connectCode;
		public bool IsUndefined => _lifetimeNum == int.MinValue;
		public bool IsNegative => _lifetimeNum < 0;
		public bool IsFlipped { get; set; } = false;

		public static Lifetime ForGlobal() => new Lifetime(int.MinValue + 1);
		public static Lifetime ForThis(bool isFlipped = false) => new Lifetime(-1) { _connectCode = 0, IsFlipped = isFlipped };
		public static Lifetime ForReturn() => new Lifetime(int.MinValue) { _connectCode = 1 };
		public static Lifetime ForArgument() => new Lifetime(0);
		public static Lifetime ForRefbArgument() => new Lifetime(-2);
		public static Lifetime ForOuterArea() => new Lifetime(-3) { _connectCode = 2 };
		public static Lifetime Undefined() => new Lifetime();


		public Lifetime()
		{
			_lifetimeNum = int.MinValue;
			_connectCode = -1;
			IsFlipped = false;
		}

		public Lifetime(int lifetimeNum)
		{
			_lifetimeNum = lifetimeNum;
			_connectCode = -1;
			IsFlipped = false;
		}

		public void Connect(Lifetime forConnect)
		{
			_connectCode = forConnect._connectCode;
		}

		private static bool Connected(Lifetime a, Lifetime b) => a._connectCode != -1 && a._connectCode == b._connectCode;

		public static bool operator <=(Lifetime a, Lifetime b)
		{
			if (Connected(a, b)) return true;

			if (a.IsUndefined || b.IsUndefined) return false;
			if (a.IsNegative && b.IsNegative) return false;

			return ((a.IsFlipped == b.IsFlipped) && a._lifetimeNum >= b._lifetimeNum) || 
				((a.IsFlipped != b.IsFlipped) && (a._lifetimeNum <= b._lifetimeNum));
		}

		public static bool operator >=(Lifetime a, Lifetime b)
		{
			if (Connected(a, b)) return true;

			if (a.IsUndefined || b.IsUndefined) return false;
			if (a.IsNegative && b.IsNegative) return false;

			return (((a.IsFlipped == b.IsFlipped) && a._lifetimeNum <= b._lifetimeNum)) || 
				((a.IsFlipped != b.IsFlipped) && (a._lifetimeNum >= b._lifetimeNum));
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

		public bool LifetimeNumEquals(Lifetime another)
		{
			return _lifetimeNum == another._lifetimeNum;
		}
	}
}
