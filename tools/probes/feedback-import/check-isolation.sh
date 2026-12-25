#!/bin/sh
# Fixed test-only runtime guard. Never output process metadata.
set -eu
if ! awk '
    $1 == "Uid:" || $1 == "Gid:" {
        if (NF != 5 || $2 != 1654 || $3 != 1654 || $4 != 1654 || $5 != 1654) exit 1
        seen[$1]++
    }
    $1 == "CapInh:" || $1 == "CapPrm:" || $1 == "CapEff:" || $1 == "CapBnd:" || $1 == "CapAmb:" {
        if (NF != 2 || length($2) != 16 || $2 !~ /^0+$/) exit 1
        seen[$1]++
    }
    $1 == "NoNewPrivs:" {
        if (NF != 2 || $2 != 1) exit 1
        seen[$1]++
    }
    END {
        if (seen["Uid:"] != 1 || seen["Gid:"] != 1 || seen["CapInh:"] != 1 ||
            seen["CapPrm:"] != 1 || seen["CapEff:"] != 1 || seen["CapBnd:"] != 1 ||
            seen["CapAmb:"] != 1 || seen["NoNewPrivs:"] != 1) exit 1
    }
' /proc/self/status >/dev/null 2>&1 || ! awk '
    $5 == "/" {
        count++
        split($6, options, ",")
        for (i in options) if (options[i] == "ro") readonly++
    }
    END { if (count != 1 || readonly != 1) exit 1 }
' /proc/self/mountinfo >/dev/null 2>&1; then
    printf '%s\n' 'Synthetische Vorschau: Laufzeitisolation nicht bestätigt.' >&2
    exit 1
fi
# The new process inherits the verified UID/GID, empty capability bounding
# set and no-new-privileges. No input or network access is added.
exec dotnet /preview/CraftOS.FeedbackPreview.dll "$@"
