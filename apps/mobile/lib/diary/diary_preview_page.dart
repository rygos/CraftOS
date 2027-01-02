import 'package:craftos_mobile/design_system.dart';
import 'package:flutter/services.dart';
import 'package:material_ui/material_ui.dart';

import 'diary_preview.dart';

/// Synthetic/local only; deliberately not registered in app navigation or
/// connected to a personal session, actual order DTO, storage or transport.
class DiaryPreviewPage extends StatefulWidget {
  const DiaryPreviewPage({
    required this.definition,
    required this.basis,
    super.key,
  });
  final DiaryPreviewDefinition definition;
  final DiaryPreviewBasis? basis;

  @override
  State<DiaryPreviewPage> createState() => _DiaryPreviewPageState();
}

class _DiaryPreviewPageState extends State<DiaryPreviewPage>
    with WidgetsBindingObserver {
  DiaryPreviewDraft? _draft;
  bool _foreground = true;
  bool _requiresRefresh = false;
  bool _disposed = false;
  int _epoch = 0;
  int _choiceEpoch = 0;
  int _weatherEpoch = 0;
  // Weak identity markers: an old fixture must not re-open this mounted view.
  final Expando<bool> _retired = Expando<bool>('retired diary basis');

  @override
  void initState() {
    super.initState();
    final binding = WidgetsBinding.instance;
    binding.addObserver(this);
    _foreground =
        binding.lifecycleState == null ||
        binding.lifecycleState == AppLifecycleState.resumed;
    _requiresRefresh = !_foreground;
    if (!_foreground) _retire(widget.basis);
  }

  @override
  void dispose() {
    _disposed = true;
    WidgetsBinding.instance.removeObserver(this);
    _discard();
    super.dispose();
  }

  void _retire(DiaryPreviewBasis? basis) {
    if (basis != null) _retired[basis] = true;
  }

  void _discard() {
    _draft = null;
    _epoch++;
    _choiceEpoch++;
  }

  @override
  void didUpdateWidget(covariant DiaryPreviewPage oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (!identical(oldWidget.definition, widget.definition) ||
        !identical(oldWidget.basis, widget.basis)) {
      _retire(oldWidget.basis);
      if (!_foreground) _retire(widget.basis);
      _discard();
      _requiresRefresh = !_foreground;
    }
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    if (_disposed || !mounted) return;
    final next = state == AppLifecycleState.resumed;
    if (next == _foreground) return;
    setState(() {
      _foreground = next;
      if (!next) {
        _requiresRefresh = true;
        _retire(widget.basis);
        _discard();
      }
    });
  }

  DiaryPreviewBasis? get _basis {
    if (_disposed || !_foreground || _requiresRefresh) return null;
    final basis = widget.basis;
    return basis == null || _retired[basis] == true ? null : basis;
  }

  DiaryPreviewBasis? _active(int epoch, {int? choiceEpoch}) {
    final basis = _basis;
    if (!mounted ||
        _disposed ||
        epoch != _epoch ||
        (choiceEpoch != null && choiceEpoch != _choiceEpoch) ||
        basis == null ||
        !basis.allows(widget.definition) ||
        (_draft != null &&
            (!identical(_draft!.definition, widget.definition) ||
                !identical(_draft!.basis, basis)))) {
      return null;
    }
    return basis;
  }

  void _change(
    int epoch,
    DiaryPreviewDraft Function(DiaryPreviewDraft) mutate, {
    int? choiceEpoch,
  }) {
    final basis = _active(epoch, choiceEpoch: choiceEpoch);
    if (basis == null) return;
    setState(() {
      _draft = mutate(_draft ?? DiaryPreviewDraft.start(widget.definition, basis));
    });
  }

  @override
  Widget build(BuildContext context) {
    final definition = widget.definition;
    final basis = _basis;
    final draft = _draft;
    final status = previewDiary(definition, basis, draft);
    final allowed = status != DiaryPreviewStatus.blocked;
    final epoch = _epoch;
    final choiceEpoch = _choiceEpoch;
    final choice = draft?.choice ?? DiaryObstructionChoice.unspecified;

    return Scaffold(
      body: SafeArea(
        child: SingleChildScrollView(
          padding: const EdgeInsets.all(CraftDesign.space4),
          keyboardDismissBehavior: ScrollViewKeyboardDismissBehavior.onDrag,
          child: Center(
            child: ConstrainedBox(
              constraints: const BoxConstraints(maxWidth: 520),
              child: CraftPanel(
                title: 'Bautagebuch-Vorschau',
                children: [
                  const Text(
                    'Nur synthetische, lokale Vorschau. Nichts wird gespeichert, übertragen, unterschrieben oder fachlich bestätigt. Beim Verlassen verfallen die Eingaben.',
                  ),
                  if (!allowed) const Text('Wetter: unbekannt.'),
                  if (allowed) ...[
                    const SizedBox(height: CraftDesign.space4),
                    Text('Tag: ${definition.window.day} (Berlin, vorgegebene Grenzen)'),
                    Text('UTC-Beginn: ${definition.window.start.wire}'),
                    Text('UTC-Ende: ${definition.window.end.wire}'),
                    Text(
                      definition.head.expectedRevision == 0
                          ? 'Neuer synthetischer Entwurf'
                          : 'Entwurf zum vorgegebenen Stand ${definition.head.expectedRevision}',
                    ),
                    KeyedSubtree(
                      key: ValueKey('summary-$epoch'),
                      child: _input(
                        key: const ValueKey('diary-summary'),
                        semanticId: 'craftos.diary.summary',
                        label: 'Tagesbericht (Pflicht)',
                        limit: diarySummaryLimit,
                        rejected: draft?.rejectedSummary == true,
                        onEdit: (value) => _change(
                          epoch,
                          (draft) => draft.editSummary(value),
                        ),
                        onReject: () => _change(
                          epoch,
                          (draft) => draft.rejectSummary(),
                        ),
                      ),
                    ),
                    const SizedBox(height: CraftDesign.space4),
                    _weather(epoch, _weatherEpoch, definition.assignment.scope.siteId, draft),
                    const SizedBox(height: CraftDesign.space4),
                    const Text('Behinderungen (Pflichtentscheidung)'),
                    Wrap(
                      spacing: CraftDesign.space2,
                      runSpacing: CraftDesign.space2,
                      children: [
                        for (final (label, mode) in [
                          ('Keine Behinderungen', DiaryObstructionChoice.none),
                          ('Behinderungen angeben', DiaryObstructionChoice.observations),
                        ])
                          MergeSemantics(
                            child: Semantics(
                              selected: choice == mode,
                              child: OutlinedButton.icon(
                                icon: choice == mode
                                    ? const ExcludeSemantics(
                                        child: Icon(Icons.check, size: 18),
                                      )
                                    : null,
                                style: choice == mode
                                    ? OutlinedButton.styleFrom(
                                        backgroundColor: CraftDesign.accent,
                                        foregroundColor: CraftDesign.onAccent,
                                      )
                                    : null,
                                onPressed: () => _change(
                                  epoch,
                                  (draft) {
                                    if (draft.choice != mode) _choiceEpoch++;
                                    return draft.choose(mode);
                                  },
                                  choiceEpoch: choiceEpoch,
                                ),
                                label: Text(label),
                              ),
                            ),
                          ),
                      ],
                    ),
                    if (choice == DiaryObstructionChoice.observations &&
                        draft != null) ...[
                      const SizedBox(height: CraftDesign.space4),
                      const Text(
                        'Zeiten als UTC, genau sieben Nachkommastellen (z. B. 2026-12-24T07:00:00.0000000Z). Überlappungen bleiben einzelne Beobachtungen.',
                      ),
                      for (final (index, row) in draft.rows.indexed)
                        KeyedSubtree(
                          key: ValueKey('row-$epoch-$choiceEpoch-${row.rowKey}'),
                          child: _row(epoch, choiceEpoch, index + 1, row),
                        ),
                      OutlinedButton(
                        onPressed: draft.canAdd
                            ? () => _change(
                                epoch,
                                (draft) => draft.add(),
                                choiceEpoch: choiceEpoch,
                              )
                            : null,
                        child: const Text('Behinderung hinzufügen'),
                      ),
                      if (!draft.canAdd)
                        const Text('Höchstens 64 Behinderungen je Entwurf.'),
                    ],
                    const SizedBox(height: CraftDesign.space4),
                    OutlinedButton(
                      onPressed: () {
                        if (_active(epoch) == null) return;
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
                      DiaryPreviewStatus.blocked =>
                        'Gesperrt: Aktuelle synthetische Basis fehlt. Erneut bereitstellen lassen.',
                      DiaryPreviewStatus.invalid =>
                        'Ungültige Eingaben. Bitte korrigieren.',
                      DiaryPreviewStatus.incomplete =>
                        'Offen: Angaben oder Pflichtentscheidung fehlen.',
                      DiaryPreviewStatus.provisional =>
                        'Lokal prüfbereit. Kein serverseitiger Tagesbericht oder Abschluss.',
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

  Widget _weather(int epoch, int generation, String siteId, DiaryPreviewDraft? draft) {
    final input = draft?.weatherInput;
    final editing = input?.siteId != null;
    final manual = draft?.weather == DiaryWeather.manualUnconfirmed;
    void change(DiaryPreviewDraft Function(DiaryPreviewDraft) update) {
      if (generation == _weatherEpoch) _change(epoch, update);
    }

    return Column(
      key: ValueKey('weather-$epoch-$generation'),
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Semantics(header: true, child: const Text('Wetter (optional)')),
        Text('Baustelle: $siteId'),
        const SizedBox(height: CraftDesign.space2),
        if (input != null && input.siteId != null) ...[
          const Text('Quelle: manuelle Beobachtung (unbestätigt).'),
          const Text(
            'Datum und Uhrzeit wie beim UTC-Beginn eingeben, mit sieben Nachkommastellen und Z am Ende. '
            'Die Beschreibung darf bis zu 512 UTF-8-Bytes enthalten.',
          ),
          for (final field in DiaryWeatherField.values)
            _input(
              key: ValueKey('diary-weather-${field.name}'),
              semanticId: 'craftos.diary.weather.${field.name}',
              label: field == DiaryWeatherField.observedUtc ? 'Zeitpunkt (UTC)' : 'Wetter vor Ort',
              limit: field == DiaryWeatherField.observedUtc ? diaryUtc7Limit : diaryWeatherLimit,
              // Keep multiline input even for UTC. Flutter's single-line
              // formatter would strip LF before length and UTC validation.
              rejected: field == DiaryWeatherField.observedUtc
                  ? input.rejectedTime
                  : input.rejectedDescription,
              onEdit: (value) => change((d) => d.editWeather(field, value)),
              onReject: () => change((d) => d.rejectWeather(field)),
            ),
        ],
        Semantics(
          liveRegion: true,
          child: Text(manual
              ? 'Wetter: manuell beobachtet, unbestätigt.'
              : editing
                  ? 'Wetter: unbekannt. Zeitpunkt und Beschreibung prüfen. Unvollständige oder ungültige Angaben bleiben unberücksichtigt.'
                  : 'Wetter: unbekannt.'),
        ),
        const SizedBox(height: CraftDesign.space2),
        OutlinedButton(
          onPressed: () => change((d) {
            _weatherEpoch++;
            return editing ? d.clearWeather() : d.beginWeather(siteId);
          }),
          child: Text(editing ? 'Beobachtung entfernen' : 'Wetter für diese Baustelle erfassen'),
        ),
      ],
    );
  }

  Widget _row(
    int epoch,
    int choiceEpoch,
    int number,
    DiaryObservationDraft row,
  ) => Column(
    crossAxisAlignment: CrossAxisAlignment.stretch,
    children: [
      const Divider(),
      Semantics(header: true, child: Text('Behinderung $number')),
      for (final (field, label) in [
        (DiaryObservationInput.start, 'Beginn (UTC) · $number'),
        (DiaryObservationInput.end, 'Ende (UTC) · $number'),
        (DiaryObservationInput.cause, 'Ursache · $number'),
        (DiaryObservationInput.impact, 'Auswirkung · $number'),
      ])
        _input(
          key: ValueKey('diary-row-${row.rowKey}-${field.name}'),
          semanticId: 'craftos.diary.${row.rowKey}.${field.name}',
          label: label,
          limit: diaryObservationInputLimit(field),
          singleLine:
              field == DiaryObservationInput.start ||
              field == DiaryObservationInput.end,
          rejected: row.rejected.contains(field),
          onEdit: (value) => _change(
            epoch,
            (draft) => draft.edit(row.rowKey, field, value),
            choiceEpoch: choiceEpoch,
          ),
          onReject: () => _change(
            epoch,
            (draft) => draft.reject(row.rowKey, field),
            choiceEpoch: choiceEpoch,
          ),
        ),
      const SizedBox(height: CraftDesign.space2),
      OutlinedButton(
        onPressed: () => _change(
          epoch,
          (draft) => draft.remove(row.rowKey),
          choiceEpoch: choiceEpoch,
        ),
        child: Text('Behinderung $number entfernen'),
      ),
    ],
  );

  Widget _input({
    required Key key,
    required String semanticId,
    required String label,
    required int limit,
    required bool rejected,
    required ValueChanged<String> onEdit,
    required VoidCallback onReject,
    bool singleLine = false,
  }) => Padding(
    padding: const EdgeInsets.only(top: CraftDesign.space4),
    child: MergeSemantics(
      child: Semantics(
        identifier: semanticId,
        label: label,
        child: TextField(
          key: key,
          autocorrect: false,
          enableSuggestions: false,
          enableIMEPersonalizedLearning: false,
          autofillHints: null,
          keyboardType: singleLine ? TextInputType.text : TextInputType.multiline,
          minLines: singleLine ? 1 : 2,
          maxLines: singleLine ? 1 : 4,
          maxLength: limit,
          maxLengthEnforcement: MaxLengthEnforcement.none,
          inputFormatters: [
            TextInputFormatter.withFunction((previous, proposed) {
              if (proposed.text.length <= limit) return proposed;
              onReject();
              return previous; // full rejection, never silently truncate
            }),
          ],
          decoration: InputDecoration(
            label: ExcludeSemantics(child: Text(label)),
            errorMaxLines: 4,
            errorText: rejected ? 'Zu lange Eingabe verworfen. Erneut eingeben.' : null,
          ),
          onChanged: onEdit,
        ),
      ),
    ),
  );
}
