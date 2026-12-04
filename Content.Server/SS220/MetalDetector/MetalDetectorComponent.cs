// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Audio;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.MetalDetector;

public enum MetalDetectorMode : byte
{
    /// <summary>Штатный режим: реагирует на контрабанду.</summary>
    Standard,

    /// <summary>Секретный режим после ЕМАГа: контрабанду пропускает, а «чистых» бьёт током.</summary>
    Secret,
}

/// <summary>
/// Рамка металлодетектора: если в её проёме есть существо с контрабандой
/// в любом контейнере, звучит писк и появляется красная рамка.
/// </summary>
[RegisterComponent]
public sealed partial class MetalDetectorComponent : Component
{
    /// <summary>Интервал между сканами в секундах.</summary>
    [DataField] public float ScanInterval = 0.25f;

    /// <summary>Радиус поиска существ вокруг рамки.</summary>
    [DataField] public float ScanRange = 1.5f;

    /// <summary>Максимальное расстояние от центра рамки до цели, чтобы её засчитало.</summary>
    [DataField] public float DetectionRadius = 0.75f;

    /// <summary>Максимальная глубина рекурсии при осмотре контейнеров.</summary>
    [DataField] public int MaxContainerDepth = 8;

    /// <summary>Пауза между срабатываниями сирены и разряда в секундах.</summary>
    [DataField] public float Cooldown = 5f;

    /// <summary>Сколько секунд висит спрайт тревоги.</summary>
    [DataField] public float AlarmDuration = 4f;

    /// <summary>Урон от разряда в секретном режиме.</summary>
    [DataField] public int ShockDamage = 25;

    /// <summary>Длительность стана от разряда в секундах.</summary>
    [DataField] public float ShockDuration = 2f;

    /// <summary>Коэффициент силы тока: изоляция цель не спасает.</summary>
    [DataField] public float ShockSiemens = 1f;

    /// <summary>Звук разряда.</summary>
    [DataField] public SoundSpecifier ShockSound = new SoundCollectionSpecifier("sparks");

    /// <summary>Всплывающий текст при разряде.</summary>
    [DataField] public LocId ShockPopup = "metaldetector-popup-shock";

    /// <summary>Спрайт обычной тревоги.</summary>
    [DataField] public EntProtoId AlarmProto = "KumaroMetalDetectorAlarm";

    /// <summary>Спрайт тревоги в секретном режиме.</summary>
    [DataField] public EntProtoId SecretAlarmProto = "KumaroMetalDetectorSecretAlarm";

    /// <summary>Звук сирены при обнаружении контрабанды.</summary>
    [DataField] public SoundSpecifier Beep = new SoundPathSpecifier("/Audio/Effects/beep1.ogg");

    /// <summary>Стандартные фразы при обнаружении контрабанды — выбирается случайная.</summary>
    [DataField]
    public string[] ContrabandMessages =
    {
        "metaldetector-contraband-1",
        "metaldetector-contraband-2",
        "metaldetector-contraband-3",
        "metaldetector-contraband-4",
    };

    /// <summary>Фраза, когда контрабанды не найдено.</summary>
    [DataField] public LocId ClearMessage = "metaldetector-announce-clear";

    /// <summary>Фраза, когда контрабанду перекинули через рамку.</summary>
    [DataField] public LocId ThrownMessage = "metaldetector-thrown";

    /// <summary>Фраза для клоуна с чистыми карманами.</summary>
    [DataField] public LocId ClownGoodMessage = "metaldetector-clown-good";

    /// <summary>Фраза для клоуна с контрабандой.</summary>
    [DataField] public LocId ClownBadMessage = "metaldetector-clown-bad";

    /// <summary>Всплывающий текст при обнаружении контрабанды.</summary>
    [DataField] public LocId ContrabandPopup = "metaldetector-popup-contraband";

    /// <summary>Фразы секретного режима перед разрядом — выбирается случайная.</summary>
    [DataField]
    public LocId[] SecretMessages =
    {
        "metaldetector-announce-goodboy-1",
        "metaldetector-announce-goodboy-2",
        "metaldetector-announce-goodboy-3",
        "metaldetector-announce-goodboy-4",
    };

    /// <summary>Текущий режим работы рамки.</summary>
    [DataField] public MetalDetectorMode Mode = MetalDetectorMode.Standard;

    /// <summary>Слоты инвентаря, которые проверяются на контрабанду.</summary>
    [DataField]
    public string[] Slots =
    {
        "head", "mask", "neck", "ears", "eyes", "id", "belt", "suitstorage",
        "back", "outerClothing", "jumpsuit", "gloves", "shoes", "pocket1", "pocket2",
    };

    /// <summary>Время следующего скана.</summary>
    [ViewVariables] public TimeSpan NextScan;

    /// <summary>Время, до которого сирена и разряд не срабатывают повторно.</summary>
    [ViewVariables] public TimeSpan NextAlarm;

    /// <summary>Кто был в рамке на прошлом скане: фразы звучат только при входе.</summary>
    [ViewVariables] public HashSet<EntityUid> Visitors = new();

    /// <summary>Временный набор посетителей, чтобы не выделять память на каждый скан.</summary>
    [ViewVariables] public HashSet<EntityUid> VisitorsScratch = new();
}
