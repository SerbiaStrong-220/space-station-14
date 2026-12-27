using System.Text;
using System.Text.RegularExpressions;
using Content.Shared.Chat;
using Content.Shared.Speech.Components;
using Content.Shared.Speech.EntitySystems;
using Content.Shared.StatusEffect;
using Robust.Shared.Prototypes;

namespace Content.Server.Speech.EntitySystems;

public sealed partial class RatvarianLanguageSystem : SharedRatvarianLanguageSystem //SS220-cogchamp-accent
{
    [Dependency] private StatusEffectsSystem _statusEffects = default!; //SS220-cogchamp-accent

    private static readonly ProtoId<StatusEffectPrototype> RatvarianKey = "RatvarianLanguage";

    // This is the word of Ratvar and those who speak it shall abide by His rules:
    /*
     * Any time the word "of" occurs, it's linked to the previous word by a hyphen: "I am-of Ratvar"
     * Any time "th", followed by any two letters occurs, you add a grave (`) between those two letters: "Thi`s"
     * In the same vein, any time "ti" followed by one letter occurs, you add a grave (`) between "i" and the letter: "Ti`me"
     * Wherever "te" or "et" appear and there is another letter next to the "e", add a hyphen between "e" and the letter: "M-etal/Greate-r"
     * Where "gua" appears, add a hyphen between "gu" and "a": "Gu-ard"
     * Where the word "and" appears it's linked to all surrounding words by hyphens: "Sword-and-shield"
     * Where the word "to" appears, it's linked to the following word by a hyphen: "to-use"
     * Where the word "my" appears, it's linked to the following word by a hyphen: "my-light"
     * Any Ratvarian proper noun is not translated: Ratvar, Nezbere, Sevtug, Nzcrentr and Inath-neq
        * This only applies if they're being used as a proper noun: armorer/Nezbere
     */

    private static Regex THPattern = new Regex(@"th\w\B", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static Regex ETPattern = new Regex(@"\Bet", RegexOptions.Compiled);
    private static Regex TEPattern = new Regex(@"te\B",RegexOptions.Compiled);
    private static Regex OFPattern = new Regex(@"(\s)(of)");
    private static Regex TIPattern = new Regex(@"ti\B", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static Regex GUAPattern = new Regex(@"(gu)(a)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static Regex ANDPattern = new Regex(@"\b(\s)(and)(\s)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static Regex TOMYPattern = new Regex(@"(to|my)\s", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex ProperNouns = new Regex(@"(?<![\p{L}\p{M}\p{N}_])(?:ratvar|nezbere|sevtuq|nzcrentr|inath-neq|ратвар)(?![\p{L}\p{M}\p{N}_])", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant); //SS220-cogchamp-accent
    private const string RussianAlphabet = "абвгдеёжзийклмнопрстуфхцчшщъыьэюя"; //SS220-cogchamp-accent

    public override void Initialize()
    {
        //SS220-cogchamp-accent start
        // Encode the result of ordinary accents, so their word/sound substitutions still occur.
        SubscribeLocalEvent<RatvarianLanguageComponent, TransformSpeechEvent>(OnAccent, after: [typeof(AccentSystem)]);
        //SS220-cogchamp-accent end
    }

    public override void DoRatvarian(EntityUid uid, TimeSpan time, bool refresh, StatusEffectsComponent? status = null)
    {
        if (!Resolve(uid, ref status, false))
            return;

        _statusEffects.TryAddStatusEffect<RatvarianLanguageComponent>(uid, RatvarianKey, time, refresh, status);
    }

    //SS220-cogchamp-accent start
    private void OnAccent(Entity<RatvarianLanguageComponent> ent, ref TransformSpeechEvent args)
    {
        if (args.Cancelled)
            return;

        args.Message = Translate(args.Message);
    }
    //SS220-cogchamp-accent end

    //SS220-cogchamp-accent begin
    private static string Translate(string message)
    {
        var finalMessage = new StringBuilder(message.Length);
        // Identify complete names before inserting any Ratvarian hyphens, otherwise an inserted
        // hyphen could turn part of an ordinary word into an apparent proper name.
        var position = 0;
        foreach (Match name in ProperNouns.Matches(message))
        {
            AppendTranslatedGap(finalMessage, message[position..name.Index], position != 0);
            finalMessage.Append(name.Value);
            position = name.Index + name.Length;
        }

        AppendTranslatedGap(finalMessage, message[position..], position != 0);
        return finalMessage.ToString();
    }

    private static void AppendTranslatedGap(StringBuilder builder, string text, bool followsName)
    {
        // Keep the preceding word boundary for ANDPattern when this gap follows a proper
        // name. The temporary prefix is removed before rotation.
        var ruleTranslation = followsName ? "x" + text : text;
        ruleTranslation = THPattern.Replace(ruleTranslation, "$&`");
        ruleTranslation = TEPattern.Replace(ruleTranslation, "$&-");
        ruleTranslation = ETPattern.Replace(ruleTranslation, "-$&");
        ruleTranslation = OFPattern.Replace(ruleTranslation, "-$2");
        ruleTranslation = TIPattern.Replace(ruleTranslation, "$&`");
        ruleTranslation = GUAPattern.Replace(ruleTranslation, "$1-$2");
        ruleTranslation = ANDPattern.Replace(ruleTranslation, "-$2-");
        ruleTranslation = TOMYPattern.Replace(ruleTranslation, "$1-");

        // Rotate the gaps directly so punctuation and whitespace survive unchanged.
        AppendRotated(builder, ruleTranslation.AsSpan(followsName ? 1 : 0));
    }

    private static void AppendRotated(StringBuilder builder, ReadOnlySpan<char> text)
    {
        foreach (var letter in text)
        {
            if (letter is >= 'a' and <= 'z')
                builder.Append((char) ('a' + (letter - 'a' + 13) % 26));
            else if (letter is >= 'A' and <= 'Z')
                builder.Append((char) ('A' + (letter - 'A' + 13) % 26));
            else
                builder.Append(RotateRussianLetter(letter));
        }
    }
    //SS220-cogchamp-accent end

    //SS220-cogchamp-accent start
    /// <summary>
    /// Applies the same 13-letter shift to Russian letters, preserving case.
    /// The Latin rules and non-alphabetic characters are unchanged.
    /// </summary>
    private static char RotateRussianLetter(char letter)
    {
        var index = RussianAlphabet.IndexOf(char.ToLowerInvariant(letter));
        if (index < 0)
            return letter;

        var rotated = RussianAlphabet[(index + 13) % RussianAlphabet.Length];
        return char.IsUpper(letter) ? char.ToUpperInvariant(rotated) : rotated;
    }
    //SS220-cogchamp-accent end
}
