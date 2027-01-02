# P06-02/12 · Lokale Lesbarkeit der V1-Metadaten (#349)

Der [Decoder](../../apps/mobile/lib/offline/order_package_metadata.dart)
prüft ausschließlich übergebene Auftrags- und Checklistenbytes gegen ein
vorhandenes Manifest. Er vergleicht Länge und SHA-256 beider Originalfolgen
vor dem Dekodieren. Der V1-Auftrag wiederholt nur einen Teil des Kontexts.
Weitere Angaben wie die Geräteidentität stammen ausschließlich aus dem
Manifest. Daraus entsteht kein Berechtigungsnachweis.

Die interne [Paketvorbereitung](../../src/Modules/FieldService/Application/OfflineOrderPacket.cs)
prüft die Grenzen der mobilen V1-Definition vor der Serialisierung.
Bei mehr als 100 Feldern oder mehr als 200 UTF-16-Codeeinheiten pro
Feldtitel liefert `Compose` kein Paket (`null`). Das gilt auch für ungültige
UTF-16-Folgen, Steuerzeichen und Titel, die nach mobilem `trim()` leer sind.
Die ursprüngliche Checkliste und ihre Unterlagen bleiben unverändert.
Der Decoder prüft eingehende Pakete weiterhin selbst und lehnt unlesbare
Metadaten vollständig ab. Die Pflichtunterlagen müssen in derselben
Reihenfolge und Fassung referenziert sein. Der Decoder liest ihre Nutzdaten
nicht und bestätigt keine Prüfung dieser Daten.

Die unregistrierte [Speicherprüfung](../../apps/mobile/lib/offline/order_package_storage.dart)
`assessStoredOfflineOrderMetadata` benötigt eine neue geschützte Transaktion
nach dem Commit. Sie prüft Marker, Manifest und alle Pflichtobjekte und
dekodiert die Metadaten aus denselben rückgelesenen Bytes. Vorher und
nachher müssen Berechtigung, sichere Zeit und Profilbindung passen.
Fehlt dieser Nachweis, gilt `unavailable`. Ohne vollständigen Bytebeleg
gilt `incomplete`. Ein vollständiges, aber lokal unlesbares Paket ergibt
`uninterpretable`. Nur `interpretable` nennt Generation und Manifest-Digest.
Die reine Byteprüfung bleibt unabhängig. Es gibt keine Nutzdaten zurück
und keinen Rückgriff auf eine andere Generation.

Der aufrufende Schutzpfad muss die Transaktion und die abschließenden
nativen Prüfungen selbst absichern. Die Beobachtung erteilt keine Freigabe
für „Offline verfügbar“, Bearbeitung, Abschluss oder Synchronisation.

Die [synthetischen Tests](../../apps/mobile/test/order_package_metadata_test.dart)
nutzen die V1-Bytes aus `OfflineOrderPacketTests` mit und ohne Team und
prüfen auch semantisch ungültige Pakete mit jeweils passendem Hash. Sie
benötigen kein Geräteprofil. Der Prüfvertrag gilt für die native mobile
Dart-Laufzeit; ein Web-Build benötigt eine eigene numerische Wire-Prüfung.
