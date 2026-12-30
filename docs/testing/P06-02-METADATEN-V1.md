# P06-02/12 · Lokale Lesbarkeit der V1-Metadaten (#349)

Der [Decoder](../../apps/mobile/lib/offline/order_package_metadata.dart)
prüft ausschließlich übergebene Auftrags- und Checklistenbytes gegen ein
vorhandenes Manifest. Er vergleicht Länge und SHA-256 beider Originalfolgen
vor dem Dekodieren. Der V1-Auftrag wiederholt nur einen Teil des Kontexts.
Weitere Angaben wie die Geräteidentität stammen ausschließlich aus dem
Manifest. Daraus entsteht kein Berechtigungsnachweis.

Der [Server](../../src/Modules/FieldService/Application/OfflineOrderPacket.cs)
kann bis zu 1024 Felder mit Titeln bis 512 UTF-16-Codeeinheiten liefern.
Die mobile Definition unterstützt höchstens 100 Felder und 200 Einheiten.
Darüber verweigert der Decoder das gesamte Ergebnis ohne Kürzung. Die
Pflichtunterlagen müssen in derselben Reihenfolge und Fassung referenziert
sein. Ihre Nutzdaten werden hier weder gelesen noch als geprüft bestätigt.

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
