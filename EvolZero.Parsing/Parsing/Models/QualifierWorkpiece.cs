using EvolZero.Core.MemebersModels;

namespace EvolZero.Parsing.Models
{
	public class QualifierWorkpiece
	{
		public string Kind { get; set; }
		public ulong ArraySize { get; set; }

		public QualifierWorkpiece(string kind, ulong arraySize)
		{
			Kind = kind;
			ArraySize = arraySize;
		}

		public QualifierWorkpiece(string kind)
		{
			Kind = kind;
		}

		public Qualifier[] ToQualifiers()
		{
			switch (Kind)
			{
				case "refo": return [new OwnQualifier(), new ReferenceQualifier()];
				case "array": return [new ArrayQualifier(ArraySize)];
				case "ref": return [new ReferenceQualifier()];
				case "own": return [new OwnQualifier()];
				default: throw new NotImplementedException();
			}
		}

		public static Qualifier[] ToQualifiers(QualifierWorkpiece workpiece)
		{
			switch (workpiece.Kind)
			{
				case "refo": return [new OwnQualifier(), new ReferenceQualifier()];
				case "array": return [new ArrayQualifier(workpiece.ArraySize)];
				case "ref": return [new ReferenceQualifier()];
				case "own": return [new OwnQualifier()];
				default: throw new NotImplementedException();
			}
		}

		public static Qualifier[] ToQualifiers(IEnumerable<QualifierWorkpiece> str) => str.SelectMany(ToQualifiers).ToArray();
	}
}
