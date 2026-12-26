import 'dart:convert';

import 'package:craftos_mobile/design_system.dart';
import 'package:craftos_mobile/reports/work_report_preview.dart';
import 'package:flutter/services.dart';
import 'package:material_ui/material_ui.dart';

/// Separate widget; not registered with navigation. The containing integration
/// owns current personal authorization, exact evidence and fresh snapshots.
class WorkReportPreviewPage extends StatefulWidget {
  const WorkReportPreviewPage({
    required this.definition,
    required this.access,
    super.key,
  });
  final ReportDefinition definition;
  final ReportAccessSnapshot? access;
  @override
  State<WorkReportPreviewPage> createState() => _WorkReportPreviewPageState();
}

class _WorkReportPreviewPageState extends State<WorkReportPreviewPage>
    with WidgetsBindingObserver {
  ReportDraft? _draft;
  bool _foreground = true;
  bool _requiresRefresh = false;
  int _epoch = 0;
  int _findingsEpoch = 0;

  @override
  void initState() {
    super.initState();
    final binding = WidgetsBinding.instance;
    binding.addObserver(this);
    _foreground =
        binding.lifecycleState == null ||
        binding.lifecycleState == AppLifecycleState.resumed;
    _requiresRefresh = !_foreground;
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    _draft = null;
    super.dispose();
  }

  void _discard() {
    _draft = null;
    _epoch++;
    _findingsEpoch++;
  }

  @override
  void didUpdateWidget(covariant WorkReportPreviewPage oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (!identical(oldWidget.definition, widget.definition) ||
        !identical(oldWidget.access, widget.access)) {
      _discard();
      _requiresRefresh = !_foreground;
    }
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    final next = state == AppLifecycleState.resumed;
    if (next == _foreground) return;
    setState(() {
      _foreground = next;
      if (!next) {
        _requiresRefresh = true;
        _discard();
      }
    });
  }

  ReportAccessSnapshot? get _access =>
      _foreground && !_requiresRefresh ? widget.access : null;

  void _change(
    int epoch,
    ReportDraft Function(ReportDraft) mutate, {
    int? findingsEpoch,
  }) {
    final a = _access;
    if (epoch != _epoch ||
        (findingsEpoch != null && findingsEpoch != _findingsEpoch) ||
        a == null ||
        !a.allows(widget.definition)) {
      return;
    }
    if (_draft != null &&
        (!identical(_draft!.definition, widget.definition) ||
            !identical(_draft!.access, a))) {
      return;
    }
    setState(() {
      _draft = mutate(_draft ?? ReportDraft.start(widget.definition, a));
    });
  }

  @override
  Widget build(BuildContext context) {
    final d = widget.definition;
    final feedback = reportFeedback(d, _access, _draft);
    final open = _draft?.open ?? OpenFindings.unspecified;
    final epoch = _epoch;
    return Scaffold(
      body: SafeArea(
        child: SingleChildScrollView(
          padding: const EdgeInsets.all(CraftDesign.space4),
          keyboardDismissBehavior: ScrollViewKeyboardDismissBehavior.onDrag,
          child: Center(
            child: ConstrainedBox(
              constraints: const BoxConstraints(maxWidth: 520),
              child: CraftPanel(
                title: 'Arbeitsbericht-Vorschau',
                children: [
                  if (feedback == null)
                    const CraftStatusNotice(
                      tone: CraftTone.warning,
                      label: 'Prüfung nötig',
                      detail: 'Gesperrt. Aktuellen Berichtsstand und Freigabe erneut prüfen lassen.',
                    )
                  else ...[
                    Text(
                      d.head.expectedRevision == 0
                          ? 'Neuer Entwurf'
                          : 'Korrekturentwurf zu Berichtsstand ${d.head.expectedRevision}. Dieser Stand bleibt unverändert.',
                      style: Theme.of(context).textTheme.titleSmall,
                    ),
                    const Text(
                      'Nur lokale Vorschau ohne Speicherung, Übertragung oder Abnahme. Beim Verlassen oder Wechsel in den Hintergrund gehen die Eingaben verloren.',
                    ),
                    const SizedBox(height: CraftDesign.space3),
                    Text(
                      'Revisionsgebundene Belege · Medien ${d.media.length} · Checklisten ${d.checklists.length}. Kein Dateiabruf.',
                    ),
                    _input(
                      ReportInput.work,
                      'Ausgeführte Arbeit (Pflicht)',
                      feedback,
                    ),
                    _input(ReportInput.result, 'Ergebnis (Pflicht)', feedback),
                    const SizedBox(height: CraftDesign.space4),
                    const Text('Offene Feststellungen (Pflichtentscheidung)'),
                    Wrap(
                      spacing: CraftDesign.space2,
                      runSpacing: CraftDesign.space2,
                      children: [
                        for (final (label, mode) in [
                          ('Keine offenen Punkte', OpenFindings.none),
                          ('Offene Punkte angeben', OpenFindings.findings),
                        ])
                          MergeSemantics(
                            child: Semantics(
                              selected: open == mode,
                              child: OutlinedButton.icon(
                                icon: open == mode
                                    ? const ExcludeSemantics(
                                        child: Icon(Icons.check, size: 18),
                                      )
                                    : null,
                                style: open == mode
                                    ? OutlinedButton.styleFrom(
                                        backgroundColor: CraftDesign.accent,
                                        foregroundColor: CraftDesign.onAccent,
                                      )
                                    : null,
                                onPressed: () => _change(epoch, (draft) {
                                  if (draft.open != mode) _findingsEpoch++;
                                  return draft.choose(mode);
                                }),
                                label: Text(label),
                              ),
                            ),
                          ),
                      ],
                    ),
                    if (open == OpenFindings.findings) ...[
                      const Text(
                        'Eine Feststellung pro Zeile. Höchstens $reportFindingCount Zeilen mit je $reportFindingLimit UTF-8-Bytes.',
                      ),
                      _input(
                        ReportInput.findings,
                        'Offene Feststellungen',
                        feedback,
                      ),
                    ],
                    const SizedBox(height: CraftDesign.space4),
                    _progress(feedback, open),
                    const SizedBox(height: CraftDesign.space4),
                    OutlinedButton(
                      onPressed: () {
                        FocusScope.of(context).unfocus();
                        setState(_discard);
                      },
                      child: const Text('Eingaben zurücksetzen'),
                    ),
                  ],
                ],
              ),
            ),
          ),
        ),
      ),
    );
  }

  Widget _progress(ReportFeedback feedback, OpenFindings open) {
    final invalid = feedback.status == ReportPreviewStatus.invalid;
    final ready = feedback.status == ReportPreviewStatus.provisional;
    final hints = [
      '${feedback.validInputs} von ${ReportInput.values.length} Pflichtangaben gültig.',
      if (invalid)
        'Ungültige Eingaben. Bitte die markierten Felder korrigieren.',
      for (final field in ReportInput.values)
        if (feedback.problems[field]?.issue == ReportIssue.missing)
          switch (field) {
            ReportInput.work => 'Ausgeführte Arbeit beschreiben.',
            ReportInput.result => 'Ergebnis ergänzen.',
            ReportInput.findings =>
              open == OpenFindings.unspecified
                  ? 'Angeben, ob es offene Punkte gibt.'
                  : 'Mindestens eine Feststellung eintragen.',
          },
      if (!feedback.allRequiredSelected)
        'Pflichtbelege fehlen. Neuen freigegebenen Stand anfordern.',
      if (ready) 'Lokal prüfbereit. Es wurde nichts gespeichert, synchronisiert oder bestätigt.',
    ];
    return CraftStatusNotice(
      tone: invalid
          ? CraftTone.danger
          : ready
          ? CraftTone.neutral
          : CraftTone.warning,
      label: ready ? 'Entwurf' : 'Noch offen',
      detail: hints.join(' '),
    );
  }

  String? _error(ReportProblem? problem, int? bytes) {
    final line = problem?.line;
    return switch (problem?.issue) {
      null || ReportIssue.missing => null,
      ReportIssue.rejected =>
        'Zu lange Eingabe verworfen. Bitte kürzer eingeben.',
      ReportIssue.blank =>
        line == null
            ? 'Bitte Text eingeben. Leerzeichen allein reichen nicht.'
            : 'Zeile $line ist leer. Bitte ausfüllen oder entfernen.',
      ReportIssue.invalidCharacter =>
        line == null
            ? 'Ungültiges Zeichen. Bitte Text prüfen.'
            : 'Zeile $line enthält ein ungültiges Zeichen.',
      ReportIssue.tooLong =>
        line == null
            ? 'Bitte kürzen. Der Text hat $bytes UTF-8-Bytes, erlaubt sind $reportTextLimit.'
            : 'Zeile $line ist zu lang. Auf höchstens $reportFindingLimit UTF-8-Bytes kürzen.',
      ReportIssue.tooMany =>
        'Höchstens $reportFindingCount Feststellungen eintragen.',
    };
  }

  Widget _input(ReportInput field, String label, ReportFeedback feedback) {
    final epoch = _epoch;
    final findingEpoch = field == ReportInput.findings ? _findingsEpoch : null;
    final limit = reportInputLimit(field);
    final text = switch (field) {
      ReportInput.work => _draft?.work ?? '',
      ReportInput.result => _draft?.result ?? '',
      ReportInput.findings => null,
    };
    final bytes = text == null ? null : utf8.encode(text).length;
    final error = _error(feedback.problems[field], bytes);
    return Padding(
      padding: const EdgeInsets.only(top: CraftDesign.space4),
      child: KeyedSubtree(
        key: ValueKey('$epoch:$findingEpoch:${field.name}'),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            ExcludeSemantics(child: Text(label)),
            const SizedBox(height: CraftDesign.space2),
            MergeSemantics(
              child: Semantics(
                identifier: 'craftos.report.${field.name}',
                label: label,
                child: TextField(
                  key: ValueKey(field),
                  autocorrect: false,
                  enableSuggestions: false,
                  enableIMEPersonalizedLearning: false,
                  autofillHints: null,
                  keyboardType: TextInputType.multiline,
                  minLines: 2,
                  maxLines: 4,
                  inputFormatters: [
                    TextInputFormatter.withFunction((previous, proposed) {
                      if (proposed.text.length <= limit) return proposed;
                      _change(
                        epoch,
                        (draft) => draft.reject(field),
                        findingsEpoch: findingEpoch,
                      );
                      return previous; // full rejection, never truncate into a valid answer
                    }),
                  ],
                  decoration: InputDecoration(
                    border: const OutlineInputBorder(),
                    error: error == null ? null : Text(error),
                  ),
                  onChanged: (value) => _change(
                    epoch,
                    (draft) => draft.edit(field, value),
                    findingsEpoch: findingEpoch,
                  ),
                ),
              ),
            ),
            if (bytes != null && error == null)
              Text(
                '$bytes von $reportTextLimit UTF-8-Bytes',
                style: Theme.of(context).textTheme.bodySmall,
              ),
          ],
        ),
      ),
    );
  }
}
