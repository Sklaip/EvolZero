using System.Numerics;

namespace EvolZero.Core.Analysis.Semantic
{
	public sealed class ConstValue
	{
		public enum Kind { Int, Double, Bool }
		public Kind ValueKind { get; }
		public BigInteger Int { get; }
		public double Double { get; }
		public bool Bool { get; }

		private ConstValue(Kind kind, BigInteger i, double d, bool b)
		{
			ValueKind = kind;
			Int = i;
			Double = d;
			Bool = b;
		}

		public static ConstValue FromInt(BigInteger v) => new ConstValue(Kind.Int, v, 0, false);
		public static ConstValue FromDouble(double v) => new ConstValue(Kind.Double, 0, v, false);
		public static ConstValue FromBool(bool v) => new ConstValue(Kind.Bool, 0, 0, v);
	}
}
