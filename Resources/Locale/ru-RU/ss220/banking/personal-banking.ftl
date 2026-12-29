ent-BankAtm = банкомат НТ
    .desc = Терминал для оплаты, снятия и внесения кредитов. Требует банковскую карту и PIN-код.
ent-BankPaymentTerminal = терминал безналичной оплаты
    .desc = Переносной терминал для выставления счетов и оплаты банковской картой.
ent-BankAtmCircuitboard = плата банкомата
    .desc = Печатная плата банкомата.
bank-personal-title = Личный кабинет
bank-atm-title = Банкомат НаноТрейзен
bank-payment-title = Терминал оплаты
bank-pda-title = Личный кабинет НТ
bank-pda-button = Банк
bank-personal-memory = Ваш банковский счёт: { $account }
    PIN-код: { $pin }
bank-personal-awaiting = Подключение к банковской системе…
bank-personal-offline = Банк недоступен
bank-card-slot = ID-карта
bank-card-inserted = Карта вставлена
bank-card-empty = Карта не вставлена
bank-eject-card = Извлечь карту
bank-logout = Выйти
bank-login = Войти
bank-replace-card = Привязать новую карту
bank-replace-card-hint = Вставьте свободную ID-карту и введите PIN своего счёта. Прежняя карта потеряет банковский доступ.
bank-card-required = Вставьте ID-карту.
bank-card-invalid = Эта карта не привязана к действующему счёту данной станции.
bank-card-replacement-denied = Нельзя привязать эту карту к вашему счёту.
bank-pin-invalid = Неверный PIN-код.
bank-pin-locked = Слишком много неверных попыток. Попробуйте через две минуты.
bank-login-required = Войдите в личный кабинет.
bank-session-expired = Время входа истекло. Введите PIN-код повторно.
bank-personal-account-number = Счёт: { $id }
bank-personal-balance = { $amount } кр.
bank-cash-heading = Наличные
bank-withdraw = Снять
bank-cash-required = Возьмите наличные или сертификат в активную руку.
bank-cash-invalid = Устройство не принимает эти деньги.
bank-personal-history = История операций
bank-personal-print = Распечатать журнал
bank-print-continue = Продолжить печать
bank-print-more = Напечатана часть большого отчёта. Нажмите «Продолжить печать».
bank-personal-history-row = { $time } | { $operation }
    { $source } → { $target } | { $amount } кр.
bank-personal-paper-heading = [color=#28486a]НАНОТРЕЙЗЕН | БАНКОВСКАЯ СЛУЖБА[/color]
    ВЫПИСКА ПО СЧЁТУ
    Станция: { $station }
    Владелец: { $name }
    Счёт: { $id }
    Остаток: { $balance } кр.
bank-personal-paper-progress = Записи: { $printed } из { $total }
bank-invoice-heading = Счёт к оплате
bank-invoice-summary = Получатель: { $name } ({ $id })
    К оплате: { $amount } кредитов.
bank-invoice-missing = Нет действующего счёта к оплате.
bank-pay-invoice = Оплатить счёт
bank-merchant-heading = Выставить счёт клиенту
bank-invoice-recipient-placeholder = Счёт получателя (пусто – ваш счёт)
bank-create-invoice = Выставить
bank-clear-invoice = Отменить
bank-invoice-created = Счёт выставлен. Приложите карту плательщика.
bank-invoice-cleared = Счёт отменён.
bank-invoice-busy = Счёт уже выставлен. Отмените его перед выставлением нового.
bank-operation-deposit = Внесение наличных
bank-operation-withdraw = Снятие наличных
bank-operation-payment = Оплата
bank-operation-salary = Зарплата
bank-operation-startingassets = Стартовые активы
bank-operation-funding = Финансирование НТ
bank-operation-cardreplacement = Замена карты
bank-operation-payrollskipped = Выплата пропущена
bank-operation-administration = Настройка ЦК
bank-nt-source = НаноТрейзен
bank-system-terminal = Банковский сервер
bank-admin-invalid-station = Укажите существующую станцию.
bank-admin-uninitialized = Реестр станции ещё не создан.
bank-claim-account = Привязать счёт
bank-claim-denied = Дополнительный счёт не найден, уже привязан к действующей карте или недоступен.
bank-session-pin-locked = Слишком много попыток в этом сеансе. Подождите 30 секунд.
bank-revoke-card = Отозвать карту
bank-revoke-card-hint = Отозвать действующую карту дополнительного счёта. Автоматически выданный личный счёт не затрагивается.
bank-operation-revokecard = Отзыв карты
bank-card-unrecognized = Карта не привязана к этому банку
bank-invoice-destination-denied = Можно выставить платёж на свой счёт или на счёт отдела, которым вы уполномочены управлять.
ent-BankPaymentTerminalEmpty = { ent-BankPaymentTerminal }
    .desc = { ent-BankPaymentTerminal.desc }

bank-deposit-complete = Средства зачислены.
bank-terminal-busy = Терминал занят.
bank-tap-paid = Оплата выполнена. Заберите чек.
bank-atm-examine-deposit = Для пополнения счёта войдите в банкомат и поднесите наличные или банковский сертификат.
bank-pos-examine-invoice = Получатель: { $name }. К оплате: { $amount } кр.
bank-pos-examine-tap = Для оплаты приложите ID-карту или КПК с картой.
bank-pos-examine-pin = Для оплаты приложите ID-карту или КПК с картой и введите PIN-код.
bank-salary-paid = Зачислена зарплата: { $amount } кр.
bank-operation-purchase = Закупка снабжения
bank-card-presented = Карта приложена
bank-card-tap-required = Приложите ID-карту или КПК с картой.
bank-pos-manage-verb = Управлять счётом
