using Foreword.Domain.Brief;

namespace Foreword.Domain.Interfaces;

/// <summary>Told, after each morning's articles, whether the NYT session looks signed in. The app acts on it; the delivery service only says.</summary>
public interface INytSessionReport
{
    void Report(NytSessionVerdict verdict);
}
