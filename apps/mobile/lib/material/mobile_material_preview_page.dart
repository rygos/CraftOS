import 'package:craftos_mobile/design_system.dart';
import 'package:craftos_mobile/material/mobile_material_preview.dart';
import 'package:flutter/services.dart';
import 'package:material_ui/material_ui.dart';

/// Synthetic-only standalone widget. Not registered in product navigation.
/// A real adapter may not treat the fixture or candidate as a permission.
class MobileMaterialPreviewPage extends StatefulWidget {
  const MobileMaterialPreviewPage({
    required this.assignment,
    required this.fixture,
    super.key,
  });
  final MaterialAssignment assignment;
  final MaterialFixture? fixture;

  @override
  State<MobileMaterialPreviewPage> createState() =>
      _MobileMaterialPreviewPageState();
}

class _MobileMaterialPreviewPageState extends State<MobileMaterialPreviewPage>
    with WidgetsBindingObserver {
  MaterialPreviewSession? _session;
  bool _foreground = true;
  bool _requiresRefresh = false;
  int _epoch = 0;
  int _formEpoch = 0;
  int _codeEpoch = 0;
  int _editEpoch = 0;
  // Weak identity markers avoid retaining old fixture contents. The bounded
  // count never resets within this widget; exhaustion is conservatively denied.
  final Expando<bool> _retiredFixtures = Expando<bool>();
  int _retiredCount = 0;
  final Set<String> _usedRequests = {};

  @override
  void initState() {
    super.initState();
    final binding = WidgetsBinding.instance;
    binding.addObserver(this);
    _foreground = binding.lifecycleState == null ||
        binding.lifecycleState == AppLifecycleState.resumed;
    _requiresRefresh = !_foreground;
    if (!_foreground) _retire(widget.fixture);
    _newSession();
  }

  void _retire(MaterialFixture? fixture) {
    if (fixture == null || _retiredFixtures[fixture] == true ||
        _retiredCount >= 128) {
      return;
    }
    _retiredFixtures[fixture] = true;
    _retiredCount++;
  }

  void _newSession() {
    final fixture = widget.fixture;
    if (_foreground && !_requiresRefresh && fixture != null &&
        _retiredCount < 128 && _retiredFixtures[fixture] != true &&
        _usedRequests.length < 128 && !_usedRequests.contains(fixture.requestId) &&
        fixture.allows(widget.assignment)) {
      _session = MaterialPreviewSession(widget.assignment, fixture);
    }
  }

  void _discard() {
    _session?.discard();
    _session = null;
    _epoch++;
    _formEpoch++;
    _codeEpoch++;
    _editEpoch++;
  }

  @override
  void didUpdateWidget(covariant MobileMaterialPreviewPage oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (!identical(oldWidget.fixture, widget.fixture) ||
        oldWidget.assignment != widget.assignment) {
      _retire(oldWidget.fixture);
      if (!_foreground) _retire(widget.fixture);
      _discard();
      // A context change with the old fixture is never fresh authorization.
      // Only a new explicitly supplied object while foreground can reopen.
      _requiresRefresh = !_foreground ||
          identical(oldWidget.fixture, widget.fixture);
      _newSession();
    }
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    final foreground = state == AppLifecycleState.resumed;
    if (foreground == _foreground) return;
    setState(() {
      _foreground = foreground;
      if (!foreground) {
        _requiresRefresh = true;
        _retire(widget.fixture);
        _discard();
      }
    });
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    _discard();
    super.dispose();
  }

  MaterialPreviewSession? get _current {
    final session = _session;
    return _foreground && !_requiresRefresh && session != null &&
        identical(session.fixture, widget.fixture) &&
        session.assignment == widget.assignment ? session : null;
  }

  void _change(int epoch, void Function(MaterialPreviewSession) change,
      {int? formEpoch, int? codeEpoch, int? editEpoch}) {
    final session = _current;
    if (!mounted || epoch != _epoch ||
        (formEpoch != null && formEpoch != _formEpoch) ||
        (codeEpoch != null && codeEpoch != _codeEpoch) ||
        (editEpoch != null && editEpoch != _editEpoch) ||
        session == null || !session.editable) {
      return;
    }
    setState(() { _editEpoch++; change(session); });
  }

  void _reset(int epoch, int editEpoch) {
    if (!mounted || epoch != _epoch || editEpoch != _editEpoch ||
        _current == null) {
      return;
    }
    FocusScope.of(context).unfocus();
    setState(() {
      _discard();
      _newSession();
      if (_session == null) _requiresRefresh = true;
    });
  }

  void _confirm(int epoch, int editEpoch) {
    final session = _current;
    if (!mounted || epoch != _epoch || editEpoch != _editEpoch ||
        session == null || !session.editable) {
      return;
    }
    setState(() {
      final result = session.confirm(widget.fixture);
      if (result != null) {
        _usedRequests.add(result.requestId);
        _editEpoch++;
        FocusScope.of(context).unfocus();
      }
    });
  }

  @override
  Widget build(BuildContext context) {
    final session = _current;
    final evaluation = session?.evaluate(widget.fixture);
    final state = evaluation?.state ?? MaterialPreviewState.blocked;
    final epoch = _epoch, formEpoch = _formEpoch,
        codeEpoch = _codeEpoch, editEpoch = _editEpoch;
    final match = session?.previewMatch(widget.fixture);
    final pin = match?.pin;
    final missing = evaluation?.missing;
    final pending = state == MaterialPreviewState.pending;
    return Scaffold(
      body: SafeArea(
        child: SingleChildScrollView(
          padding: const EdgeInsets.all(CraftDesign.space4),
          keyboardDismissBehavior: ScrollViewKeyboardDismissBehavior.onDrag,
          child: Center(
            child: ConstrainedBox(
              constraints: const BoxConstraints(maxWidth: 520),
              child: CraftPanel(
                title: 'Material-Vorschau · Testdaten',
                children: [
                  const Text(
                    'Nur synthetische Vorschau. Kein echter Lagerbestand, keine Kamera, keine Buchung, Bestellung oder Übertragung.',
                  ),
                  if (session != null) ...[
                    const SizedBox(height: CraftDesign.space4),
                    const Text('Kennzeichnung manuell eingeben (kein URL-Aufruf).'),
                    Wrap(
                      spacing: CraftDesign.space2,
                      runSpacing: CraftDesign.space2,
                      children: [
                        for (final (label, kind) in [
                          ('Barcode', MaterialCodeKind.barcode),
                          ('QR-Code', MaterialCodeKind.qr),
                        ])
                          _choice(label, session.kind == kind, session.editable
                              ? () => _change(epoch, (s) {
                                  if (s.kind != kind) {
                                    _formEpoch++;
                                    _codeEpoch++;
                                  }
                                  s.chooseCode(kind);
                                }, codeEpoch: codeEpoch, editEpoch: editEpoch)
                              : null),
                      ],
                    ),
                    if (!pending)
                      _field('code', 'Kennzeichnung',
                          materialScanLimit(session.kind), session),
                    if (pin != null) ...[
                      Text('Synthetischer Treffer · Einheit ${pin.unit}'),
                      Text('Freie Testmenge: ${materialAmount(materialFree(pin)!)} ${pin.unit}'),
                      if (pin.needsSerial) const Text('Serienpflicht · genau eine Einheit.'),
                      if (pin.needsBatch) const Text('Chargenpflicht · fest gebundene Kennzeichnung.'),
                      if (!pending) ...[
                        const SizedBox(height: CraftDesign.space4),
                        const Text('Absicht ausdrücklich wählen'),
                        Wrap(
                          spacing: CraftDesign.space2,
                          runSpacing: CraftDesign.space2,
                          children: [
                            _choice('Verbrauch prüfen',
                                session.action == MaterialAction.consume,
                                match?.mayConsume == true ? () => _change(epoch,
                                    (s) => s.chooseAction(MaterialAction.consume),
                                    formEpoch: formEpoch, editEpoch: editEpoch) : null),
                            _choice('Fehlmenge melden',
                                session.action == MaterialAction.reportShortage,
                                match?.mayReportShortage == true ? () => _change(epoch,
                                    (s) => s.chooseAction(MaterialAction.reportShortage),
                                    formEpoch: formEpoch, editEpoch: editEpoch) : null),
                          ],
                        ),
                        _field('quantity', 'Benötigte Menge (Dezimalpunkt)', 16, session),
                        _field('unit', 'Einheit (genau wie angezeigt)', 16, session),
                        _field('reason', 'Grund (Testtext, ASCII)', 300, session),
                      ],
                    ],
                    if (missing != null && missing > BigInt.zero &&
                        (state == MaterialPreviewState.shortage ||
                            state == MaterialPreviewState.ready || pending) && pin != null)
                      Text('Fehlmenge: ${materialAmount(missing)} ${pin.unit}'),
                    if (pending && session.candidate != null)
                      Text(session.candidate!.action == MaterialAction.consume
                          ? 'Offene Verbrauchsabsicht: ${materialAmount(session.candidate!.quantity)} ${session.candidate!.pin.unit}'
                          : 'Offene Fehlmengenabsicht: ${materialAmount(session.candidate!.missing)} ${session.candidate!.pin.unit}'),
                    const SizedBox(height: CraftDesign.space4),
                    if (!pending)
                      OutlinedButton(
                        style: OutlinedButton.styleFrom(backgroundColor: CraftDesign.accent,
                            foregroundColor: CraftDesign.onAccent),
                        onPressed: state == MaterialPreviewState.ready
                            ? () => _confirm(epoch, editEpoch) : null,
                        child: const Text('Absicht lokal bestätigen'),
                      ),
                    OutlinedButton(
                      onPressed: () => _reset(epoch, editEpoch),
                      child: Text(pending
                          ? 'Versuch verwerfen (neue Testvorlage nötig)'
                          : 'Eingaben zurücksetzen'),
                    ),
                  ],
                  const SizedBox(height: CraftDesign.space4),
                  Semantics(
                    liveRegion: true,
                    child: Text(switch (state) {
                      MaterialPreviewState.blocked => 'Gesperrt: Aktuelle synthetische Testvorlage fehlt.',
                      MaterialPreviewState.incomplete => 'Offen: Angaben oder ausdrückliche Auswahl fehlen.',
                      MaterialPreviewState.invalid => 'Ungültige Eingaben. Bitte korrigieren (keine Rundung).',
                      MaterialPreviewState.unavailable => 'Kein freigegebener eindeutiger Testtreffer oder keine Aktionsfreigabe.',
                      MaterialPreviewState.shortage => 'Verbrauch nicht prüfbereit. Keine Teilbuchung; Fehlmenge getrennt wählen.',
                      MaterialPreviewState.conflict => 'Keine Fehlmenge im aktuellen Teststand.',
                      MaterialPreviewState.ready => 'Lokal prüfbereit. Noch keine Absicht bestätigt.',
                      MaterialPreviewState.pending => 'Nur lokal offene Absicht. Keine Buchung, Bestellung oder Serverquittung.',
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

  Widget _choice(String label, bool selected, VoidCallback? action) =>
      MergeSemantics(
        child: Semantics(
          selected: selected,
          child: OutlinedButton(
            onPressed: action,
            style: selected ? OutlinedButton.styleFrom(
              backgroundColor: CraftDesign.accent,
              foregroundColor: CraftDesign.onAccent,
            ) : null,
            child: Text(label),
          ),
        ),
      );

  Widget _field(String field, String label, int limit, MaterialPreviewSession session) {
    final epoch = _epoch, formEpoch = _formEpoch, codeEpoch = _codeEpoch;
    // A changed code clears the rest of the form. Old callbacks from the
    // unmounted subordinate fields must not populate a different scan.
    final kind = session.kind;
    void edit(String value) => _change(epoch, (s) {
      if (s.kind != kind) return;
      if (field == 'code' && s.scan.code != value) _formEpoch++;
      s.edit(field, value);
    }, formEpoch: field == 'code' ? null : formEpoch, codeEpoch: codeEpoch);
    return Padding(
      padding: const EdgeInsets.only(top: CraftDesign.space4),
      child: KeyedSubtree(
        key: ValueKey(field == 'code'
            ? '$epoch:$codeEpoch:code' : '$epoch:$formEpoch:$field'),
        child: TextField(
          key: ValueKey(field),
          autocorrect: false,
          enableSuggestions: false,
          enableIMEPersonalizedLearning: false,
          autofillHints: null,
          maxLength: limit,
          maxLengthEnforcement: MaxLengthEnforcement.none,
          inputFormatters: [
            TextInputFormatter.withFunction((previous, proposed) {
              if (proposed.text.length <= limit) return proposed;
              edit(proposed.text); // mark rejected; do not silently truncate
              return previous;
            }),
          ],
          decoration: InputDecoration(labelText: label),
          onChanged: edit,
        ),
      ),
    );
  }
}
