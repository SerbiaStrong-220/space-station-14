forensic-pad-verb-text = Get samples
forensic-pad-verb-message = Collect samples from the object.
forensic-pad-verb-no-samples = There are no samples to collect from this object.
micro-fiber-scanner-verb-text = Collect a scanner sample
micro-fiber-scanner-verb-message = Scan the object in the selected mode and dispense a sample capsule.
micro-fiber-scanner-mode-surface = microfiber collection
micro-fiber-scanner-mode-own = item sample
micro-fiber-scanner-mode-label = Mode
micro-fiber-scanner-mode-verb = Select mode
micro-fiber-scanner-mode-tooltip =
    Microfibers collects traces of gloves, clothing
    and equipment from an item's surface.

    Sample reads the item's own code.
    Items without a code cannot be sampled.
micro-fiber-scanner-mode-surface-short = Microfibers
micro-fiber-scanner-mode-own-short = Sample
micro-fiber-scanner-mode-selected = Scanner mode: { $mode }.
micro-fiber-scanner-switch-hint = Use the scanner in hand to select
    a mode from the radial menu.
micro-fiber-scanner-no-own-sample = Scan refused: the object has no individual sample of its own.
micro-fiber-scanner-mode-changed = Scan interrupted: the scanner mode changed.
micro-fiber-scanner-slot-name = Empty capsule
micro-fiber-scanner-eject = Eject capsule
micro-fiber-scanner-load-capsule = Insert an empty sample capsule into the scanner.
micro-fiber-scanner-loaded = Capsule loaded
micro-fiber-scanner-empty = No capsule
micro-fiber-capsule-unused = This capsule is empty. Insert it into a microfiber scanner.
micro-fiber-capsule-used = This capsule contains a collected sample. Insert it into a microfiber analyzer to examine the sample.
micro-fiber-capsule-label = microfiber sample: { $source }
micro-fiber-sample-collection = Mode: { $mode } · Collected at { $time }
micro-fiber-capsule-source = Sample source: { $source }
micro-fiber-analyzer-slot-name = Microfiber sample
micro-fiber-analyzer-interface-title = Microfiber Analyzer
micro-fiber-analyzer-interface-number = № { $number }
micro-fiber-analyzer-interface-number-caption = SERIAL
micro-fiber-analyzer-interface-number-caption-second-line = NUMBER
micro-fiber-analyzer-interface-number-tooltip = Analyzer number: { $number }
micro-fiber-analyzer-interface-brand = NT
micro-fiber-analyzer-interface-eject = Eject sample
micro-fiber-analyzer-interface-clear = Clear without analysis
micro-fiber-analyzer-interface-confirm-clear = Erase the sample and return the capsule?
micro-fiber-analyzer-interface-analyze = Analyze sample
micro-fiber-analyzer-interface-analyzing = Analyzing the sample…
micro-fiber-analyzer-interface-ready = The sample is ready for analysis.
micro-fiber-analyzer-interface-analysis-interrupted = Analysis interrupted: the sample was removed.
micro-fiber-analyzer-interface-description = Description
micro-fiber-analyzer-interface-description-placeholder = Enter a sample description…
micro-fiber-analyzer-interface-save-description = Save
micro-fiber-analyzer-interface-description-conflict = Description changed by another operator
micro-fiber-analyzer-interface-description-reload = Load saved text
micro-fiber-analyzer-interface-description-keep = Keep draft
micro-fiber-analyzer-interface-history = History
micro-fiber-analyzer-interface-compare-history = Compare samples
micro-fiber-analyzer-interface-compare-first = First sample
micro-fiber-analyzer-interface-compare-second = Second sample
micro-fiber-analyzer-interface-compare-run = Compare
micro-fiber-analyzer-interface-compare-instructions = Select two samples from the history and press Compare.
micro-fiber-analyzer-interface-compare-sample = { $sample } · { $mode }
micro-fiber-analyzer-interface-compare-same-sample = Select two different samples.
micro-fiber-analyzer-interface-compare-profile-count = Matching glove sample codes: { $count }
micro-fiber-analyzer-interface-compare-storage-micro-fiber-count = Matching storage sample codes: { $count }
micro-fiber-analyzer-interface-compare-no-profiles = No matching glove sample codes.
micro-fiber-analyzer-interface-compare-no-storage-micro-fibers = No matching storage sample codes.
micro-fiber-analyzer-interface-compare-note = A matching sample code identifies a specific pair of gloves or individual storage item, but does not establish its owner.
micro-fiber-analyzer-interface-compare-not-enough = You need two analyzed samples
    in the history to compare them.
micro-fiber-analyzer-interface-current-sample = Unexamined sample
micro-fiber-analyzer-interface-history-empty = History is empty.
micro-fiber-analyzer-interface-history-sample = Sample { $identifier }
micro-fiber-analyzer-interface-source-heading = { $source }
micro-fiber-analyzer-interface-analyzed-at = Analysis time: { $time }
micro-fiber-analyzer-print-description-changed = Printing cancelled. A sample description changed. Review the record.
micro-fiber-analyzer-interface-printer-conflict = Resolve the description conflict
    before printing.
micro-fiber-analyzer-interface-printer-unsaved = Save the sample description
    before printing.
micro-fiber-analyzer-interface-printer-ready = The copier is ready to print.
micro-fiber-analyzer-interface-printer-busy = The copier is printing a document.
micro-fiber-analyzer-interface-printer-cooldown = Wait before sending
    the next document.
micro-fiber-analyzer-interface-printer-no-report = Select a sample from the history
    or compare two samples.
micro-fiber-analyzer-interface-printer-no-power = The copier has no power.
    Check its power connection.
micro-fiber-analyzer-interface-printer-no-toner = The copier has no toner.
    Insert a cartridge with toner.
micro-fiber-analyzer-interface-printer-disconnected = No copier is linked.
    Ask an engineer to link one
    to the analyzer.
micro-fiber-analyzer-port-source-name = Microfiber analysis report
micro-fiber-analyzer-port-source-description = Sends the report to the linked photocopier.
micro-fiber-analyzer-port-sink-name = Print documents
micro-fiber-analyzer-port-sink-description = Receives reports from a linked analyzer for printing.
micro-fiber-analyzer-report-title = Microfiber analysis report
micro-fiber-analyzer-comparison-report-title = Microfiber comparison report
micro-fiber-analyzer-comparison-report-header = [bold]Form NT-SEC-MFC[/bold]
    { "[head=2]Microfiber Comparison Report[/head]" }
micro-fiber-analyzer-comparison-report-sample = [head=3]Examined Sample No. { $number }[/head]
    { "[bold]Registration number:[/bold]" } { $identifier }
micro-fiber-analyzer-comparison-report-matches = [head=2]Matching Sample Codes[/head]
micro-fiber-analyzer-report-header = [bold]Form NT-SEC-GTE[/bold]
    { "[head=2]Microfiber Analysis Report[/head]" }

    { "[bold]Registration number:[/bold]" } { $identifier }
micro-fiber-analyzer-report-source = [bold]Examined object:[/bold] { $source }
micro-fiber-analyzer-report-collection = [bold]Scanner mode:[/bold] { $mode }
    { "[bold]Sample collected (elapsed round time):[/bold]" } { $time }
micro-fiber-analyzer-report-analyzed-at = [bold]Analysis completed (elapsed round time):[/bold] { $time }
micro-fiber-analyzer-report-results = [head=3]Identified Glove Samples[/head]
    { "[bold]Number of glove samples:[/bold]" } { $count }
micro-fiber-analyzer-report-trace = [bold]Sample No. { $number }[/bold]
    { "[bold]Glove appearance:[/bold]" } { $type }
    { "[bold]Sample code:[/bold]" } { $code }
micro-fiber-analyzer-report-storage-micro-fibers = [head=3]Identified Storage Samples[/head]
    { "[bold]Number of storage samples:[/bold]" } { $count }
micro-fiber-analyzer-report-storage-micro-fiber = [bold]Storage Sample No. { $number }[/bold]
    { "[bold]Storage item:[/bold]" } { $type }
    { "[bold]Sample code:[/bold]" } { $code }
micro-fiber-analyzer-report-description = [head=3]Sample Description[/head]
    { $description }
micro-fiber-analyzer-report-footer = [italic]This document was generated automatically by a microfiber analyzer.[/italic]

    { "[italic]Space for the detective's signature and stamp[/italic]" }
micro-fiber-analyzer-interface-no-capsule = Insert a capsule containing a sample.
micro-fiber-analyzer-interface-unused-capsule = The inserted capsule is empty.
micro-fiber-analyzer-interface-traces = Glove samples
micro-fiber-analyzer-interface-no-traces = No glove samples found.
micro-fiber-analyzer-interface-storage-micro-fibers = Storage samples
micro-fiber-analyzer-interface-glove-sample-number = Glove sample No. { $number }
micro-fiber-analyzer-interface-storage-sample-number = Storage sample No. { $number }
micro-fiber-analyzer-interface-empty-category = None found
micro-fiber-analyzer-interface-unknown-type = Unknown glove type
micro-fiber-analyzer-interface-unknown-item = Unknown storage item
