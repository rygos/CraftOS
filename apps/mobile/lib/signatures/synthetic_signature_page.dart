import 'package:craftos_mobile/design_system.dart';
import 'package:craftos_mobile/signatures/synthetic_signature.dart';
import 'package:flutter/gestures.dart';
import 'package:material_ui/material_ui.dart';

/// Separate synthetic fixture only; no navigation/real signer integration.
class SyntheticSignaturePage extends StatefulWidget {
  const SyntheticSignaturePage({
    required this.definition,
    required this.access,
    super.key,
  });
  final SyntheticSignatureDefinition definition;
  final SyntheticSignatureAccess? access;
  @override
  State<SyntheticSignaturePage> createState() => _SyntheticSignaturePageState();
}

class _SyntheticSignaturePageState extends State<SyntheticSignaturePage>
    with WidgetsBindingObserver {
  SyntheticSignatureDraft? _draft;
  bool _foreground = true;
  bool _requiresRefresh = false;
  int _epoch = 0;
  int? _pointer;
  final List<SignaturePoint> _points = [];
  Size? _strokeSize;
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
    _clearStroke();
    _epoch++;
  }

  void _clearStroke() {
    _pointer = null;
    _points.clear();
    _strokeSize = null;
  }

  @override
  void didUpdateWidget(covariant SyntheticSignaturePage oldWidget) {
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

  SyntheticSignatureAccess? get _access =>
      _foreground && !_requiresRefresh ? widget.access : null;
  bool _valid(int epoch) {
    final a = _access;
    return epoch == _epoch &&
        a != null &&
        a.allows(widget.definition) &&
        (_draft == null ||
            (identical(_draft!.definition, widget.definition) &&
                identical(_draft!.access, a)));
  }

  SyntheticSignatureDraft _draftForCurrent() =>
      _draft ?? SyntheticSignatureDraft.start(widget.definition, _access!);
  void _change(
    int epoch,
    SyntheticSignatureDraft Function(SyntheticSignatureDraft) mutate,
  ) {
    if (!_valid(epoch)) return;
    setState(() {
      _draft = mutate(_draftForCurrent());
    });
  }

  SignaturePoint? _point(Offset p, Size size) {
    if (!p.dx.isFinite ||
        !p.dy.isFinite ||
        !size.width.isFinite ||
        !size.height.isFinite ||
        size.width <= 0 ||
        size.height <= 0 ||
        p.dx < 0 ||
        p.dy < 0 ||
        p.dx > size.width ||
        p.dy > size.height) {
      return null;
    }
    return (
      x: (p.dx / size.width * signatureCoordinateMax).round(),
      y: (p.dy / size.height * signatureCoordinateMax).round(),
    );
  }

  void _reject() {
    _draft = _draftForCurrent().rejectStroke();
    _clearStroke();
  }

  void _down(PointerDownEvent event, Size size, int epoch) {
    if (!_valid(epoch) ||
        _draft?.cancelled == true ||
        _draft?.rejected == true) {
      return;
    }
    setState(() {
      if (_pointer != null || event.buttons != kPrimaryButton) {
        _reject();
        return;
      }
      _draft = _draftForCurrent().beginStroke();
      final point = _point(event.localPosition, size);
      if (_draft!.rejected || point == null) {
        _reject();
        return;
      }
      _pointer = event.pointer;
      _strokeSize = size;
      _points.add(point);
    });
  }

  void _append(PointerEvent event, Size size) {
    if (_strokeSize != size) {
      _reject();
      return;
    }
    final point = _point(event.localPosition, size);
    if (point == null) {
      _reject();
      return;
    }
    if (_points.last == point) return;
    if (_points.length >= signaturePointMax) {
      _reject();
      return;
    }
    _points.add(point);
  }

  void _move(PointerMoveEvent event, Size size, int epoch) {
    if (!_valid(epoch) || event.pointer != _pointer) return;
    setState(() {
      if (event.buttons != kPrimaryButton) {
        _reject();
        return;
      }
      _append(event, size);
    });
  }

  void _up(PointerUpEvent event, Size size, int epoch) {
    if (!_valid(epoch) || event.pointer != _pointer) return;
    setState(() {
      _append(event, size);
      if (_pointer == null) return;
      _draft = _draftForCurrent().addStroke(_points);
      _clearStroke();
    });
  }

  void _cancel(PointerCancelEvent event, int epoch) {
    if (!_valid(epoch) || event.pointer != _pointer) return;
    setState(_reject);
  }

  @override
  Widget build(BuildContext context) {
    final status = previewSignature(widget.definition, _access, _draft);
    final allowed = status != SignaturePreviewStatus.blocked;
    final cancelled = status == SignaturePreviewStatus.cancelled;
    final rejected = status == SignaturePreviewStatus.invalid;
    final epoch = _epoch;
    return Scaffold(
      body: SafeArea(
        child: SingleChildScrollView(
          padding: const EdgeInsets.all(CraftDesign.space4),
          child: Center(
            child: ConstrainedBox(
              constraints: const BoxConstraints(maxWidth: 520),
              child: CraftPanel(
                title: 'Synthetische Unterschrifts-Vorschau',
                children: [
                  const Text(
                    'Ausschließlich erfundene Teststriche. Keine echte Unterschrift oder Kundendaten. Nichts wird gespeichert, übertragen, unterschrieben oder abgenommen.',
                  ),
                  if (allowed) ...[
                    const SizedBox(height: CraftDesign.space4),
                    Text(
                      'Vorgegebener Test-Berichtsstand ${widget.definition.report.revision}',
                    ),
                    if (cancelled)
                      OutlinedButton(
                        onPressed: () => _change(epoch, (_) {
                          _epoch++;
                          return SyntheticSignatureDraft.start(
                            widget.definition,
                            _access!,
                          );
                        }),
                        child: const Text('Neue Vorschau starten'),
                      )
                    else ...[
                      const SizedBox(height: CraftDesign.space4),
                      const Text(
                        'Unterzeichnerrolle ausdrücklich wählen (Testrolle, keine Identität)',
                      ),
                      Wrap(
                        spacing: CraftDesign.space2,
                        runSpacing: CraftDesign.space2,
                        children: [
                          for (final (label, role) in [
                            (
                              'Test-Kundenrolle',
                              SyntheticSignerRole.customerTest,
                            ),
                            (
                              'Test-Vertretungsrolle',
                              SyntheticSignerRole.representativeTest,
                            ),
                          ])
                            MergeSemantics(
                              child: Semantics(
                                selected: _draft?.role == role,
                                child: OutlinedButton.icon(
                                  icon: _draft?.role == role
                                      ? const ExcludeSemantics(
                                          child: Icon(Icons.check, size: 18),
                                        )
                                      : null,
                                  style: _draft?.role == role
                                      ? OutlinedButton.styleFrom(
                                          backgroundColor: CraftDesign.accent,
                                          foregroundColor: CraftDesign.onAccent,
                                        )
                                      : null,
                                  onPressed: _pointer != null
                                      ? null
                                      : () => _change(
                                          epoch,
                                          (draft) => draft.choose(role),
                                        ),
                                  label: Text(label),
                                ),
                              ),
                            ),
                        ],
                      ),
                      const SizedBox(height: CraftDesign.space4),
                      const Text(
                        'Zeichnen Sie eine erfundene Linie. Einzelner Punkt ist ungültig. Maximal 32 Striche mit je 128 Punkten.',
                      ),
                      _canvas(context, epoch, rejected),
                      Text(
                        'Erfasste Teststriche: ${_draft?.strokes.length ?? 0}',
                      ),
                      Wrap(
                        spacing: CraftDesign.space2,
                        runSpacing: CraftDesign.space2,
                        children: [
                          if (rejected)
                            OutlinedButton(
                              onPressed: () => _change(epoch, (draft) {
                                _clearStroke();
                                _epoch++;
                                return draft.retryStroke();
                              }),
                              child: const Text('Zeichnung erneut versuchen'),
                            ),
                          OutlinedButton(
                            onPressed: () => _change(epoch, (draft) {
                              _clearStroke();
                              _epoch++;
                              return draft.clear();
                            }),
                            child: const Text('Zeichnung löschen'),
                          ),
                          OutlinedButton(
                            onPressed: () => _change(epoch, (draft) {
                              _clearStroke();
                              _epoch++;
                              return draft.cancel();
                            }),
                            child: const Text('Vorschau abbrechen'),
                          ),
                        ],
                      ),
                      const SizedBox(height: CraftDesign.space4),
                      OutlinedButton(
                        onPressed:
                            status == SignaturePreviewStatus.unconfirmed &&
                                _pointer == null
                            ? () => _change(
                                epoch,
                                (draft) => draft.confirmPreview(),
                              )
                            : null,
                        child: const Text('Nur Test-Vorschau bestätigen'),
                      ),
                    ],
                  ],
                  const SizedBox(height: CraftDesign.space4),
                  Semantics(
                    liveRegion: true,
                    child: Text(switch (status) {
                      SignaturePreviewStatus.blocked => 'Gesperrt: Aktueller Bericht oder synthetische Freigabe fehlt.',
                      SignaturePreviewStatus.cancelled =>
                        'Abgebrochen. Keine Erfassung vorhanden.',
                      SignaturePreviewStatus.invalid => 'Ungültiger oder abgebrochener Strich. Zeichnung erneut versuchen oder löschen.',
                      SignaturePreviewStatus.incomplete =>
                        'Offen: Testrolle oder gültiger Strich fehlt.',
                      SignaturePreviewStatus.unconfirmed =>
                        'Offen: Test-Vorschau ausdrücklich bestätigen.',
                      SignaturePreviewStatus.provisional =>
                        'Nur lokal prüfbereit. Keine Signatur oder Abnahme.',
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

  Widget _canvas(
    BuildContext context,
    int epoch,
    bool disabled,
  ) => LayoutBuilder(
    builder: (context, constraints) {
      final size = Size(constraints.maxWidth, 180);
      return Semantics(
        label: 'Zeichenfläche für erfundene Teststriche',
        image: true,
        enabled: !disabled,
        child: DecoratedBox(
          decoration: BoxDecoration(
            border: Border.all(color: Theme.of(context).colorScheme.outline),
          ),
          child: RawGestureDetector(
            gestures: disabled
                ? {}
                : {
                    EagerGestureRecognizer:
                        GestureRecognizerFactoryWithHandlers<
                          EagerGestureRecognizer
                        >(() => EagerGestureRecognizer(), (_) {}),
                  },
            child: Listener(
              key: const ValueKey('synthetic-signature-canvas'),
              behavior: HitTestBehavior.opaque,
              onPointerDown: disabled
                  ? null
                  : (event) => _down(event, size, epoch),
              onPointerMove: disabled
                  ? null
                  : (event) => _move(event, size, epoch),
              onPointerUp: disabled ? null : (event) => _up(event, size, epoch),
              onPointerCancel: disabled
                  ? null
                  : (event) => _cancel(event, epoch),
              child: CustomPaint(
                size: size,
                painter: _StrokePainter(
                  _draft?.strokes ?? [],
                  List.of(_points),
                  Theme.of(context).colorScheme.onSurface,
                ),
              ),
            ),
          ),
        ),
      );
    },
  );
}

class _StrokePainter extends CustomPainter {
  const _StrokePainter(this.strokes, this.active, this.color);
  final List<List<SignaturePoint>> strokes;
  final List<SignaturePoint> active;
  final Color color;
  @override
  void paint(Canvas canvas, Size size) {
    final ink = Paint()
      ..color = color
      ..strokeWidth = 2.5
      ..strokeCap = StrokeCap.round
      ..strokeJoin = StrokeJoin.round
      ..style = PaintingStyle.stroke;
    Offset position(SignaturePoint p) => Offset(
      p.x / signatureCoordinateMax * size.width,
      p.y / signatureCoordinateMax * size.height,
    );
    canvas.save();
    canvas.clipRect(Offset.zero & size);
    for (final stroke in [...strokes, active]) {
      if (stroke.length < 2) continue;
      final first = position(stroke.first);
      final path = Path()..moveTo(first.dx, first.dy);
      for (final point in stroke.skip(1)) {
        final next = position(point);
        path.lineTo(next.dx, next.dy);
      }
      canvas.drawPath(path, ink);
    }
    canvas.restore();
  }

  @override
  bool shouldRepaint(covariant _StrokePainter oldDelegate) =>
      !identical(strokes, oldDelegate.strokes) ||
      !identical(active, oldDelegate.active) ||
      color != oldDelegate.color;
}
