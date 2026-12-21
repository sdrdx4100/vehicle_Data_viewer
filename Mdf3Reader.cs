using System.Text;

// MDF 3 metadata uses little-endian links. Record fields have their own byte order.
sealed class Mdf3Reader(Stream stream)
{
    static ushort U16(byte[] b, int i) => BitConverter.ToUInt16(b, i);
    static uint Link(byte[] b, int i) => BitConverter.ToUInt32(b, i);
    readonly HashSet<uint> visited = [];
    Encoding encoding = Encoding.Latin1;
    bool motorola;
    int excluded;

    byte[] Block(uint address, string type, int minimum)
    {
        if (address < 64 || address > stream.Length - minimum)
            throw new InvalidDataException($"MDF 3 の {type} 参照先が不正です。");
        stream.Position = address;
        Span<byte> header = stackalloc byte[4];
        stream.ReadExactly(header);
        int length = BitConverter.ToUInt16(header[2..]);
        if (header[0] != type[0] || header[1] != type[1] || length < minimum || length > stream.Length - address)
            throw new InvalidDataException($"MDF 3 の {type} ブロックが不正です。");
        var block = new byte[length];
        header.CopyTo(block);
        stream.ReadExactly(block.AsSpan(4));
        return block;
    }

    IEnumerable<byte[]> Chain(uint address, string type, int minimum)
    {
        while (address != 0)
        {
            if (!visited.Add(address)) throw new InvalidDataException($"MDF 3 の {type} 参照が重複しています。");
            var block = Block(address, type, minimum);
            yield return block;
            address = Link(block, 4);
        }
    }

    string Text(byte[] b, int start, int size) => encoding.GetString(b, start, size).Split('\0')[0].Trim();
    string LinkedText(uint address)
    {
        if (address == 0) return "";
        var tx = Block(address, "TX", 4);
        return Text(tx, 4, tx.Length - 4);
    }

    sealed record Field(string Name, string Unit, string Comment, int Start, int Bits,
        int Kind, bool BigEndian, double Scale, double Offset)
    {
        public string Label = "";
        public double[] Values = [];

        public double Decode(ReadOnlySpan<byte> record)
        {
            int shift = Start % 8;
            var bytes = record.Slice(Start / 8, (Bits + shift + 7) / 8);
            ulong raw = 0;
            for (int i = 0; i < bytes.Length; i++)
                raw = (raw << 8) | bytes[BigEndian ? i : bytes.Length - 1 - i];
            raw >>= shift;
            int pad = 64 - Bits;
            double value = Kind switch
            {
                0 => (raw << pad) >> pad,
                1 => (long)(raw << pad) >> pad,
                2 => BitConverter.UInt32BitsToSingle((uint)raw),
                _ => BitConverter.UInt64BitsToDouble(raw)
            };
            return value * Scale + Offset;
        }
    }

    Field? ParseField(byte[] cn, int size)
    {
        int type = U16(cn, 190);
        if (Link(cn, 16) != 0 || type is > 3 and < 9 or > 16) return null;
        bool big = type <= 3 ? motorola : type <= 12;
        int kind = type <= 3 ? type : (type - 9) % 4;
        int start = U16(cn, 186) + (cn.Length >= 228 ? U16(cn, 226) * 8 : 0);
        int bits = U16(cn, 188);
        if (bits == 0 || bits + start % 8 > 64 || start + bits > size * 8 ||
            (big && (start % 8 != 0 || bits % 8 != 0)) ||
            (kind >= 2 && (start % 8 != 0 || bits != (kind == 2 ? 32 : 64)))) return null;
        string unit = "";
        double scale = 1, offset = 0;
        if (Link(cn, 8) != 0)
        {
            var cc = Block(Link(cn, 8), "CC", 46);
            unit = Text(cc, 22, 20);
            switch (U16(cc, 42))
            {
                case 65535: break;
                case 0 when cc.Length >= 62:
                    offset = BitConverter.ToDouble(cc, 46);
                    scale = BitConverter.ToDouble(cc, 54);
                    break;
                default: return null; // Never substitute raw values for unknown conversions.
            }
        }
        string name = cn.Length >= 222 ? LinkedText(Link(cn, 218)) : "";
        if (name.Length == 0) name = Text(cn, 26, 32);
        string comment = LinkedText(Link(cn, 20));
        return new(name, unit, comment.Length > 0 ? comment : Text(cn, 58, 128), start, bits, kind, big, scale, offset);
    }

    sealed class Group(int size, int count)
    {
        public readonly int Size = size, Count = count;
        public int Row;
        public Field? Master;
        public List<Field> Fields = [];
    }

    sealed record Section(uint Address, int IdBytes, Dictionary<int, Group> Groups)
    {
        public void Load(Stream input)
        {
            long bytes = Groups.Values.Sum(g => (long)(g.Size + IdBytes) * g.Count);
            if (Address < 64 || bytes > input.Length - Address)
                throw new InvalidDataException("MDF 3 のレコード領域が不足しています。");
            foreach (var g in Groups.Values.Where(g => g.Fields.Count > 0))
            {
                g.Master!.Values = new double[g.Count];
                foreach (var f in g.Fields) f.Values = new double[g.Count];
            }
            input.Position = Address;
            var buffer = new byte[Groups.Values.Max(g => g.Size)];
            long end = Address + bytes;
            while (input.Position < end)
            {
                int id = IdBytes == 0 ? 0 : input.ReadByte();
                if (!Groups.TryGetValue(id, out var g) || g.Row >= g.Count)
                    throw new InvalidDataException("MDF 3 のレコード ID または件数が不正です。");
                input.ReadExactly(buffer.AsSpan(0, g.Size));
                if (IdBytes == 2 && input.ReadByte() != id)
                    throw new InvalidDataException("MDF 3 のレコード末尾 ID が一致しません。");
                if (g.Fields.Count > 0)
                {
                    g.Master!.Values[g.Row] = g.Master.Decode(buffer);
                    foreach (var f in g.Fields) f.Values[g.Row] = f.Decode(buffer);
                }
                g.Row++;
            }
        }
    }

    public Log Read(Func<string[], bool[]?>? select)
    {
        stream.Position = 0;
        byte[] id = new byte[64];
        stream.ReadExactly(id);
        if (U16(id, 24) > 1 || U16(id, 26) != 0)
            throw new InvalidDataException("未対応の MDF 3 数値形式です。");
        motorola = U16(id, 24) == 1;
        string version = Text(id, 8, 8);
        if (U16(id, 30) != 0)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            encoding = Encoding.GetEncoding(U16(id, 30));
        }
        var names = new HashSet<string>(StringComparer.Ordinal) { "Time [s]" };
        var labels = new List<string>();
        var sections = new List<Section>();
        foreach (var dg in Chain(Link(Block(64, "HD", 164), 4), "DG", 24))
        {
            var section = new Section(Link(dg, 16), U16(dg, 22), []);
            sections.Add(section);
            foreach (var cg in Chain(Link(dg, 8), "CG", 26))
            {
                var g = new Group(U16(cg, 20), checked((int)Link(cg, 22)));
                int key = section.IdBytes == 0 ? 0 : U16(cg, 16);
                if (section.IdBytes > 2 || key > 255 || !section.Groups.TryAdd(key, g))
                    throw new InvalidDataException("MDF 3 のレコード ID 構成に対応していません。");
                int masters = 0;
                foreach (var cn in Chain(Link(cg, 8), "CN", 218))
                {
                    var field = ParseField(cn, g.Size);
                    if (U16(cn, 24) == 1) { masters++; g.Master = field; }
                    else if (field == null || U16(cn, 24) != 0) excluded++;
                    else g.Fields.Add(field);
                }
                if (masters != 1 || g.Master == null || g.Count == 0)
                {
                    excluded += g.Fields.Count;
                    g.Fields.Clear();
                }
                foreach (var f in g.Fields)
                {
                    f.Label = MdfReader.Label(names, f.Name, f.Unit);
                    labels.Add(f.Label);
                }
            }
        }
        var chosen = MdfReader.Select(labels.ToArray(), select);
        var data = new List<(string, double[], double[], string)>();
        int index = 0;
        foreach (var section in sections)
        {
            if (chosen != null)
                foreach (var g in section.Groups.Values) g.Fields.RemoveAll(_ => !chosen[index++]);
            var active = section.Groups.Values.Where(g => g.Fields.Count > 0).ToList();
            if (active.Count == 0) continue;
            section.Load(stream);
            foreach (var g in active)
            {
                var master = g.Master!;
                MdfReader.NormalizeTime(master.Values, master.Unit.ToLowerInvariant(), g.Fields[0].Label);
                foreach (var f in g.Fields) data.Add((f.Label, f.Values, master.Values, f.Comment));
            }
        }
        return MdfReader.Assemble(version, excluded, data);
    }
}
