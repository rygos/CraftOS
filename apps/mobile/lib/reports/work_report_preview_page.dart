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
    final current = _access;
    final status = previewReport(d, current, _draft);
    final allowed = status != ReportPreviewStatus.blocked;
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
                  const Text(
                    'Nur lokale Vorschau. Nichts wird gespeichert, übertragen, unterschrieben oder abgenommen.',
                  ),
                  if (allowed) ...[
                    const SizedBox(height: CraftDesign.space4),
                    Text(
                      d.head.expectedRevision == 0
                          ? 'Neuer Entwurf'
                          : 'Entwurf zum Berichtsstand ${d.head.expectedRevision}',
                    ),
                    Text(
                      'Revisionsgebundene Belege: ${d.media.length} Medien · ${d.checklists.length} Checklisten. Kein Dateiabruf.',
                    ),
                    if (!current!.allRequiredSelected(d))
                      const Text(
                        'Verpflichtende Belegreferenzen fehlen. Neuen freigegebenen Stand anfordern.',
                      ),
                    _input(ReportInput.work, 'Ausgeführte Arbeit (Pflicht)'),
                    _input(ReportInput.result, 'Ergebnis (Pflicht)'),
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
                        'Eine konkrete Feststellung je Zeile, maximal 32. Leere Zeilen sind ungültig.',
                      ),
                      _input(ReportInput.findings, 'Offene Feststellungen'),
                    ],
                    const SizedBox(height: CraftDesign.space4),
                    OutlinedButton(
                      onPressed: () {
                        FocusScope.of(context).unfocus();
                        setState(_discard);
                      },
                      child: const Text('Eingaben zurücksetzen'),
                    ),
                  ],
                  const SizedBox(height: CraftDesign.space4),
                  Semantics(
                    liveRegion: true,
                    child: Text(switch (status) {
                      ReportPreviewStatus.blocked => 'Gesperrt: Aktueller Berichtsstand oder Freigabe fehlt. Erneut prüfen lassen.',
                      ReportPreviewStatus.invalid =>
                        'Ungültige Eingaben. Bitte korrigieren.',
                      ReportPreviewStatus.incomplete =>
                        'Offen: Angaben oder verpflichtende Belege fehlen.',
                      ReportPreviewStatus.provisional => 'Lokal prüfbereit. Kein serverseitiger Bericht oder Abschluss.',
                    }),
                  ),
                ],
              ),
            ),
          ),
        ),
      ),
    );
  }

  Widget _input(ReportInput field, String label) {
    final epoch = _epoch;
    final findingEpoch = field == ReportInput.findings ? _findingsEpoch : null;
    final limit = reportInputLimit(field);
    return Padding(
      padding: const EdgeInsets.only(top: CraftDesign.space4),
      child: KeyedSubtree(
        key: ValueKey('$epoch:$findingEpoch:${field.name}'),
        child: TextField(
          key: ValueKey(field),
          autocorrect: false,
          enableSuggestions: false,
          enableIMEPersonalizedLearning: false,
          autofillHints: null,
          keyboardType: TextInputType.multiline,
          minLines: 2,
          maxLines: 4,
          maxLength: limit,
          maxLengthEnforcement: MaxLengthEnforcement.none,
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
            labelText: label,
            errorText: _draft?.rejected.contains(field) == true
                ? 'Zu lange Eingabe verworfen. Erneut eingeben.'
                : null,
          ),
          onChanged: (value) => _change(
            epoch,
            (draft) => draft.edit(field, value),
            findingsEpoch: findingEpoch,
          ),
        ),
      ),
    );
  }
}
