using System.Xml;
using System.Xml.Linq;

namespace AeTool.Connectors;

/// <summary>
/// Lecture du XML reçu de l'extérieur (export Archi, feuilles d'un classeur, dessin draw.io). Toute déclaration DOCTYPE
/// est refusée : ni le format d'échange ArchiMate ni le format xlsx n'en contiennent, et c'est par elle que passent les
/// attaques par entités (lecture de fichiers du serveur, expansion démesurée). Aucune ressource externe n'est résolue.
/// <para>
/// SEC-01, point 7 : la taille, la profondeur et le nombre d'éléments sont bornés pendant la lecture, avant que le
/// document n'existe en mémoire. Une profondeur démesurée ferait déborder la pile des parcours récursifs
/// (<c>Model.Flatten</c>), et ce débordement tue le processus sans pouvoir être rattrapé. Pour mesure, le jeu Hydréane :
/// profondeur 11, 16 422 éléments, 1,5 Mo.
/// </para>
/// </summary>
public static class SafeXml
{
    /// <summary>
    /// Octets lus au plus par document : 100 Mo. Le refus est dit en clair. En UTF-8, un caractère tient au moins un
    /// octet : cette limite joue toujours avant celle des caractères.
    /// </summary>
    public const long MaxBytes = 100_000_000;
    /// <summary>Caractères au plus par document (second rempart, dans le lecteur lui-même).</summary>
    public const long MaxCharacters = 100_000_000;
    /// <summary>Profondeur d'imbrication au plus ; la racine est au niveau 1.</summary>
    public const int MaxDepth = 64;
    /// <summary>Éléments au plus par document.</summary>
    public const int MaxElements = 1_000_000;

    private static readonly XmlReaderSettings Settings = new()
    {
        DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaxCharacters,
    };

    /// <summary>Lit un document ; au-delà d'une limite, <see cref="InvalidDataException"/> au message présentable.</summary>
    public static XDocument Load(Stream stream)
    {
        using var reader = new BoundedReader(XmlReader.Create(new BoundedStream(stream), Settings));
        return XDocument.Load(reader);
    }

    /// <summary>Un refus de limite, marqué comme tel : son message parvient tel quel à l'utilisateur.</summary>
    public static InvalidDataException Refusal(string message) => DecompressionBudget.LimitError(message);

    private sealed class BoundedReader(XmlReader inner) : XmlReader
    {
        private int _elements;

        public override bool Read()
        {
            var more = inner.Read();
            if (more && inner.NodeType == XmlNodeType.Element)
            {
                if (inner.Depth + 1 > MaxDepth)
                    throw Refusal($"Fichier refusé : il imbrique plus de {MaxDepth} niveaux d'éléments.");
                if (++_elements > MaxElements)
                    throw Refusal("Fichier refusé : il compte plus d'un million d'éléments.");
            }
            return more;
        }

        public override int AttributeCount => inner.AttributeCount;
        public override string BaseURI => inner.BaseURI;
        public override int Depth => inner.Depth;
        public override bool EOF => inner.EOF;
        public override bool IsEmptyElement => inner.IsEmptyElement;
        public override string LocalName => inner.LocalName;
        public override string NamespaceURI => inner.NamespaceURI;
        public override XmlNameTable NameTable => inner.NameTable;
        public override XmlNodeType NodeType => inner.NodeType;
        public override string Prefix => inner.Prefix;
        public override ReadState ReadState => inner.ReadState;
        public override string Value => inner.Value;
        public override string GetAttribute(int i) => inner.GetAttribute(i);
        public override string? GetAttribute(string name) => inner.GetAttribute(name);
        public override string? GetAttribute(string name, string? namespaceURI) => inner.GetAttribute(name, namespaceURI);
        public override string? LookupNamespace(string prefix) => inner.LookupNamespace(prefix);
        public override bool MoveToAttribute(string name) => inner.MoveToAttribute(name);
        public override bool MoveToAttribute(string name, string? ns) => inner.MoveToAttribute(name, ns);
        public override bool MoveToElement() => inner.MoveToElement();
        public override bool MoveToFirstAttribute() => inner.MoveToFirstAttribute();
        public override bool MoveToNextAttribute() => inner.MoveToNextAttribute();
        public override bool ReadAttributeValue() => inner.ReadAttributeValue();
        public override void ResolveEntity() => inner.ResolveEntity();
        protected override void Dispose(bool disposing) { if (disposing) inner.Dispose(); base.Dispose(disposing); }
    }

    /// <summary>Compte les octets réellement lus : la taille annoncée d'un flux n'est pas fiable.</summary>
    private sealed class BoundedStream(Stream inner) : Stream
    {
        private long _read;
        private int Count(int n)
        {
            _read += n;
            if (_read > MaxBytes) throw Refusal($"Fichier refusé : il dépasse {MaxBytes / 1_000_000} Mo.");
            return n;
        }
        public override int Read(byte[] buffer, int offset, int count) => Count(inner.Read(buffer, offset, count));
        public override int Read(Span<byte> buffer) => Count(inner.Read(buffer));
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
