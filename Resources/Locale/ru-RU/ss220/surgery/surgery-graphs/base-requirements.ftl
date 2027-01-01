# used for requirement that LocIds don't show
surgery-requirement-whitelist-no-text = {" "}

surgery-requirement-tool-miss = Вы не знаете что хотите с этим делать!

surgery-strap-bed-requirement-description = Пациент должен лежать на операционном столе, кровати или на полу
surgery-strap-bed-requirement-failure = Вы не можете провести операцию, пока пациент не лежит на операционном столе, кровати или на полу. Если он пристёгнут к чему-то другому, отстегните его

surgery-requirement-tool-required-scalpel = Инструмент для хирургического [color=lightblue]разреза[/color] ({ ent-Scalpel })
surgery-requirement-tool-required-retractor = Инструмент для хирургической [color=lightblue]манипуляции[/color] ({ ent-Retractor })
surgery-requirement-tool-required-hemostat = Инструмент для [color=lightblue]зажима[/color] сосудов ({ ent-Hemostat })
surgery-requirement-tool-required-saw = Инструмент для [color=lightblue]распиливания[/color] костей ({ ent-SawElectric })
surgery-requirement-tool-required-bone-gel = гель для [color=lightblue]восстановления[/color] костей ({ ent-BoneGel })
surgery-requirement-tool-required-cautery = Инструмент способного точечно [color=lightblue]прижечь[/color] рану ({ ent-Cautery })
surgery-requirement-tool-required-bonesetter = Инструмент для [color=lightblue]вправления[/color] костей ({ ent-BoneSetter })
surgery-requirement-tool-required-drill = Инструмент для [color=lightblue]сверления[/color] костной ткани ({ ent-Drill })
surgery-requirement-tool-required-shears = Инструмент для [color=lightblue]ампутации[/color] ({ ent-AmputationShears })
surgery-requirement-tool-required-specific = [color=gold]Особый[/color] инструмент

surgery-requirement-operating-computer-description = Нужна [color=lightblue]хирургическая дискета[/color] с протоколом операции
surgery-requirement-operating-computer-failure = В консоли сканера тела нет дискеты с протоколом этой операции!
surgery-requirement-congenital-trait-description = У пациента должно быть [color=lightblue]врождённое[/color] неврологическое расстройство
surgery-requirement-congenital-trait-failure = У пациента нет врождённых неврологических расстройств!

surgery-organ-name-head = голова
surgery-organ-name-arm-left = левая рука
surgery-organ-name-arm-right = правая рука
surgery-organ-name-hand-left = левая кисть
surgery-organ-name-hand-right = правая кисть
surgery-organ-name-leg-left = левая нога
surgery-organ-name-leg-right = правая нога
surgery-organ-name-foot-left = левая стопа
surgery-organ-name-foot-right = правая стопа
surgery-organ-name-brain = мозг
surgery-organ-name-eyes = глаза
surgery-organ-name-tongue = язык
surgery-organ-name-ears = уши
surgery-organ-name-appendix = аппендикс
surgery-organ-name-lungs = лёгкие
surgery-organ-name-heart = сердце
surgery-organ-name-stomach = желудок
surgery-organ-name-liver = печень
surgery-organ-name-kidneys = почки

surgery-requirement-has-organ-description = У пациента должен быть орган: [color=lightblue]{ $organ }[/color]
surgery-requirement-has-organ-failure = Требуемый орган ({ $organ }) отсутствует!

surgery-requirement-reagent-in-hand-description = Держать в руке ёмкость с [color=lightblue]реагентом[/color] { $reagent } в количестве как минимум { $amount }
surgery-requirement-reagent-in-hand-failure-message = Для этого действия нужно держать в руке ёмкость с [color=lightblue]реагентом[/color] { $reagent } в количестве как минимум { $amount }

surgery-requirement-hold-organ-description = Держать в руке орган: [color=lightblue]{ $organ }[/color]
surgery-requirement-hold-organ-failure = Нужно держать в руке орган: { $organ }!
surgery-requirement-no-organ-description = У пациента не должно быть органа: [color=lightblue]{ $organ }[/color]
surgery-requirement-no-organ-failure = У пациента уже есть этот орган ({ $organ })!
surgery-requirement-no-prosthesis-description = Вместо органа не должен стоять протез: [color=lightblue]{ $organ }[/color]
surgery-requirement-no-prosthesis-failure = Здесь стоит протез ({ $organ }), его нужно снять!
surgery-requirement-has-prosthesis-description = У пациента должен стоять протез: [color=lightblue]{ $organ }[/color]
surgery-requirement-has-prosthesis-failure = Протеза ({ $organ }) здесь нет!
surgery-requirement-hold-prosthesis-description = Держать в руке протез: [color=lightblue]{ $organ }[/color]
surgery-requirement-hold-prosthesis-failure = Нужно держать в руке протез: { $organ }!
surgery-requirement-hold-not-prosthesis-description = Пришить можно только живую часть тела: [color=lightblue]{ $organ }[/color]
surgery-requirement-hold-not-prosthesis-failure = Протез не пришивают, его устанавливают!
surgery-requirement-not-rotten-organ-description = Орган не должен быть сгнившим: [color=lightblue]{ $organ }[/color]
surgery-requirement-not-rotten-organ-failure = Орган ({ $organ }) сгнил, его можно только заменить!
surgery-requirement-compatible-organ-description = Орган должен подходить [color=lightblue]организму пациента[/color]
surgery-requirement-compatible-organ-failure = Этот орган несовместим с организмом пациента!
surgery-requirement-has-bones-description = У пациента есть [color=lightblue]кости[/color]
surgery-requirement-has-bones-failure = У пациента нет костей!
surgery-requirement-boneless-description = У пациента [color=lightblue]нет костей[/color]
surgery-requirement-boneless-failure = У пациента есть кости!

to-extract-heart = Извлечь сердце
to-insert-heart = Пересадить сердце
to-extract-lungs = Извлечь лёгкие
to-insert-lungs = Пересадить лёгкие
to-extract-liver = Извлечь печень
to-insert-liver = Пересадить печень
to-extract-stomach = Извлечь желудок
to-insert-stomach = Пересадить желудок
to-extract-kidneys = Извлечь почки
to-insert-kidneys = Пересадить почки
to-extract-appendix = Удалить аппендикс
to-extract-brain = Извлечь мозг
to-insert-brain = Пересадить мозг
to-extract-eyes = Извлечь глаза
to-insert-eyes = Пересадить глаза
to-extract-tongue = Извлечь язык
to-insert-tongue = Пересадить язык
to-extract-ears = Извлечь уши
to-insert-ears = Пересадить уши

to-repair-lungs = Лобэктомия: удалить повреждённую долю лёгкого
to-repair-heart = Шунтирование сердца
to-repair-liver = Гепатэктомия: удалить повреждённую часть печени
to-repair-stomach = Гастрэктомия: удалить повреждённую часть желудка
to-repair-eyes = Восстановить сетчатку

surgery-pathology-requirement-description-lungs-failure = Отказ [color=lightblue]лёгких[/color]
surgery-pathology-requirement-failure-lungs-failure = Лёгкие пациента не нуждаются в операции!
surgery-pathology-requirement-description-heart-failure = Отказ [color=lightblue]сердца[/color]
surgery-pathology-requirement-failure-heart-failure = Сердце пациента не нуждается в операции!
surgery-pathology-requirement-description-liver-failure = Отказ [color=lightblue]печени[/color]
surgery-pathology-requirement-failure-liver-failure = Печень пациента не нуждается в операции!
surgery-pathology-requirement-description-stomach-failure = Отказ [color=lightblue]желудка[/color]
surgery-pathology-requirement-failure-stomach-failure = Желудок пациента не нуждается в операции!
surgery-pathology-requirement-description-eyes-failure = Разрушение [color=lightblue]сетчатки[/color]
surgery-pathology-requirement-failure-eyes-failure = Сетчатка пациента не нуждается в операции!
