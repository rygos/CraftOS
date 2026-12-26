import 'package:craftos_mobile/checklists/checklist_preview.dart';
import 'package:craftos_mobile/design_system.dart';
import 'package:flutter/services.dart';
import 'package:material_ui/material_ui.dart';

/// Isolated widget, intentionally not connected to navigation/login/storage.
/// The caller owns current authorization and supplies a fresh snapshot after
/// foreground changes or a new definition. No historical answer is retained.
class ChecklistPreviewPage extends StatefulWidget {
  const ChecklistPreviewPage({
    required this.definition,
    required this.access,
    super.key,
  });

  final ChecklistDefinition definition;
  final ChecklistAccessSnapshot? access;

  @override
  State<ChecklistPreviewPage> createState() => _ChecklistPreviewPageState();
}

class _ChecklistPreviewPageState extends State<ChecklistPreviewPage>
    with WidgetsBindingObserver {
  ChecklistDraft? _draft;
  int _epoch = 0;
  bool _foreground = true;
  bool _requiresRefresh = false;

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
    _discard();
    super.dispose();
  }

  void _discard() {
    _draft = null;
    _epoch++;
  }

  @override
  void didUpdateWidget(covariant ChecklistPreviewPage oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (!identical(oldWidget.definition, widget.definition) ||
        !identical(oldWidget.access, widget.access)) {
      _discard();
      // A new access snapshot supplied while backgrounded is not sufficient.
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

  ChecklistAccessSnapshot? get _access =>
      _foreground && !_requiresRefresh ? widget.access : null;

  void _set(int epoch, String id, ChecklistAnswer? answer) {
    if (!mounted || epoch != _epoch) return;
    final current = _access;
    if (current == null ||
        !current.allows(widget.definition)) {
      return;
    }
    if (_draft != null &&
        (!identical(_draft!.definition, widget.definition) ||
            !identical(_draft!.access, current))) {
      return;
    }
    setState(() {
      _draft = (_draft ?? ChecklistDraft.start(widget.definition, current))
          .withAnswer(id, answer);
    });
  }

  @override
  Widget build(BuildContext context) {
    final definition = widget.definition;
    final review = reviewChecklist(definition, _access, _draft);
    final status = review.status;
    final allowed = status != ChecklistPreviewStatus.blocked;
    return Scaffold(
      body: SafeArea(
        child: SingleChildScrollView(
          padding: const EdgeInsets.all(CraftDesign.space4),
          keyboardDismissBehavior: ScrollViewKeyboardDismissBehavior.onDrag,
          child: Center(
            child: ConstrainedBox(
              constraints: const BoxConstraints(maxWidth: 520),
              child: CraftPanel(
                title: 'Checklisten-Vorschau',
                children: [
                  const Text(
                    'Nur lokale Vorschau. Nichts wird gespeichert, übertragen oder serverseitig abgeschlossen.',
                  ),
                  const SizedBox(height: CraftDesign.space4),
                  if (allowed) ...[
                    Text(switch (definition.version.kind) {
                      ChecklistKind.installation => 'Montage',
                      ChecklistKind.inspection => 'Prüfung',
                      ChecklistKind.maintenance => 'Wartung',
                    }, style: Theme.of(context).textTheme.titleLarge),
                    Text(
                      'Listenstand ${definition.version.revision} · Vorlagenstand ${definition.version.templateRevision}',
                    ),
                    Text(
                      'Freigaben im aktuellen Stand: ${definition.sheets.length} Unterlage(n). Kein Dokumentabruf in dieser Vorschau.',
                    ),
                    const SizedBox(height: CraftDesign.space4),
                    Text(
                      '${review.requiredValid} von ${review.requiredTotal} '
                      'Pflichtangaben gültig',
                      style: Theme.of(context).textTheme.titleMedium,
                    ),
                    Text(
                      'Ausdrücklich offene Schritte: ${review.openSteps} · '
                      'Ungültige Angaben: ${review.invalidCount}',
                    ),
                    const Text(
                      'Nur Eingabeprüfung; auch alle gültigen Pflichtangaben '
                      'sind keine Abnahme.',
                    ),
                    for (var index = 0; index < review.fields.length; index++)
                      KeyedSubtree(
                        key: ValueKey('$_epoch:${review.fields[index].field.id}'),
                        child: _input(review.fields[index], index),
                      ),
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
                      ChecklistPreviewStatus.blocked => 'Gesperrt: Aktueller Listenstand oder Freigabe fehlt. Erneut prüfen lassen.',
                      ChecklistPreviewStatus.invalid =>
                        'Ungültige Eingaben. Bitte korrigieren.',
                      ChecklistPreviewStatus.incomplete =>
                        'Offen: Angaben oder bestätigte Schritte fehlen.',
                      ChecklistPreviewStatus.provisional =>
                        'Lokal prüfbereit. Keine serverseitige Abnahme.',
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

  Widget _input(ChecklistFieldDiagnostic diagnostic, int index) {
    final field = diagnostic.field;
    final title = '${field.title} (${field.required ? 'Pflicht' : 'Optional'})';
    final answer = _draft?.answers[field.id];
    final epoch = _epoch;
    final limit = field.kind == ChecklistFieldKind.number ? 31 : 1000;
    bool selected(bool? value) => value == null
        ? answer == null
        : answer is ChecklistFlag && answer.value == value;
    final isFlag =
        field.kind == ChecklistFieldKind.step ||
        field.kind == ChecklistFieldKind.yesNo;
    return Padding(
      padding: const EdgeInsets.only(top: CraftDesign.space4),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          if (isFlag) ...[
            Text(title),
            Wrap(
              spacing: CraftDesign.space2,
              runSpacing: CraftDesign.space2,
              children: [
                for (final (label, value) in [
                  ('Ja', true),
                  ('Nein', false),
                  ('Offen', null),
                ])
                  MergeSemantics(
                    child: Semantics(
                      selected: selected(value),
                      child: OutlinedButton.icon(
                        icon: selected(value)
                            ? const ExcludeSemantics(
                                child: Icon(Icons.check, size: 18),
                              )
                            : null,
                        key: ValueKey('${field.id}:$label'),
                        style: selected(value)
                            ? OutlinedButton.styleFrom(
                                backgroundColor: CraftDesign.accent,
                                foregroundColor: CraftDesign.onAccent,
                              )
                            : null,
                        onPressed: () => _set(
                          epoch,
                          field.id,
                          value == null ? null : ChecklistFlag(value),
                        ),
                        label: Text(label, semanticsLabel: '$title: $label'),
                      ),
                    ),
                  ),
              ],
            ),
          ] else
            MergeSemantics(
              child: Semantics(
                identifier: 'craftos.checklist.field.$index',
                label: title,
                child: TextField(
                  key: ValueKey(field.id),
                  autocorrect: false,
                  enableSuggestions: false,
                  enableIMEPersonalizedLearning: false,
                  autofillHints: null,
                  maxLength: limit,
                  inputFormatters: [
                    TextInputFormatter.withFunction((previous, proposed) {
                      if (proposed.text.length <= limit) return proposed;
                      _set(epoch, field.id, const ChecklistRejectedInput());
                      // Reject the whole edit, not a silently valid truncated value.
                      return previous;
                    }),
                  ],
                  maxLengthEnforcement: MaxLengthEnforcement.none,
                  keyboardType: field.kind == ChecklistFieldKind.number
                      ? const TextInputType.numberWithOptions(
                          decimal: true,
                          signed: true,
                        )
                      : TextInputType.multiline,
                  maxLines: field.kind == ChecklistFieldKind.number ? 1 : 3,
                  decoration: InputDecoration(
                    label: ExcludeSemantics(child: Text(title)),
                    errorMaxLines: 5,
                    errorText: answer is ChecklistRejectedInput
                        ? 'Zu lange Eingabe verworfen. Erneut eingeben.'
                        : diagnostic.status == ChecklistFieldStatus.invalid
                        ? field.kind == ChecklistFieldKind.number
                              ? 'Zahlenformat oder zulässigen Bereich prüfen.'
                              : 'Textformat oder Länge prüfen.'
                        : null,
                  ),
                  onChanged: (value) => _set(
                    epoch,
                    field.id,
                    value.isEmpty
                        ? null
                        : field.kind == ChecklistFieldKind.number
                        ? ChecklistNumber(value)
                        : ChecklistText(value),
                  ),
                ),
              ),
            ),
          const SizedBox(height: CraftDesign.space2),
          Text(switch (diagnostic.status) {
            ChecklistFieldStatus.valid => 'Angabe gültig',
            ChecklistFieldStatus.missingRequired => 'Pflichtangabe fehlt',
            ChecklistFieldStatus.optionalUnset => 'Optional nicht ausgefüllt',
            ChecklistFieldStatus.unfinishedStep => 'Schritt offen',
            ChecklistFieldStatus.invalid => 'Ungültige Eingabe',
          }),
          Text(
            switch (field.kind) {
              ChecklistFieldKind.step =>
                'Ja bestätigt den ausgeführten Schritt. Nein bleibt offen.',
              ChecklistFieldKind.yesNo =>
                'Ja und Nein sind gültige Antworten. Offen bedeutet keine Antwort.',
              ChecklistFieldKind.number =>
                'Punkt oder Komma als Dezimalzeichen, kein Exponent oder '
                'Tausendertrennzeichen. Maximal 31 Zeichen und 28 '
                'Nachkommastellen. Der genaue Dezimalbereich wird geprüft.',
              ChecklistFieldKind.text =>
                'Bis 1000 Zeichen. Nicht nur Leerzeichen; keine Nullzeichen.',
            },
            style: Theme.of(context).textTheme.bodySmall,
          ),
        ],
      ),
    );
  }
}
