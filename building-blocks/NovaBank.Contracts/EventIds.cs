using System.Security.Cryptography;
using System.Text;

namespace NovaBank.Contracts;

/// <summary>
/// Ids de evento DETERMINÍSTICOS (UUID v5, RFC 9562): a mesma entrada gera sempre o mesmo id.
///
/// Por que importa: com entrega "pelo menos uma vez", um consumidor pode processar a mesma mensagem duas vezes
/// e publicar a reação duas vezes. Se o id da reação fosse aleatório, as duas cópias pareceriam eventos
/// diferentes. Derivando o id de (transferência + tipo do evento), as duas cópias têm o MESMO id e o Inbox
/// do próximo consumidor descarta a segunda.
/// </summary>
public static class EventIds
{
    // Namespace fixo do NovaBank para os UUID v5 (qualquer UUID serve, desde que nunca mude)
    private static readonly Guid NovaBankNamespace = Guid.Parse("6f1c2a9e-5b0d-4c8e-9a7f-3d2b1e0c4a51");

    public static Guid Derive(Guid entityId, string eventType)
    {
        ArgumentNullException.ThrowIfNull(eventType);
        Span<byte> namespaceBytes = stackalloc byte[16];
        NovaBankNamespace.TryWriteBytes(namespaceBytes, bigEndian: true, out _);

        var name = Encoding.UTF8.GetBytes($"{entityId:D}|{eventType}");
        var input = new byte[16 + name.Length];
        namespaceBytes.CopyTo(input);
        name.CopyTo(input, 16);

        // SHA-1 aqui não é segurança: é o algoritmo que a RFC define para UUID v5 (CA5350 no .NET, S4790 no Sonar)
#pragma warning disable CA5350, S4790
        var hash = SHA1.HashData(input);
#pragma warning restore CA5350, S4790

        hash[6] = (byte)((hash[6] & 0x0F) | 0x50); // versão 5
        hash[8] = (byte)((hash[8] & 0x3F) | 0x80); // variante RFC
        return new Guid(hash.AsSpan(0, 16), bigEndian: true);
    }
}
