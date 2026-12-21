#!/usr/bin/env bash
set -uo pipefail

# Run from the Android project directory. Only retry transient repository failures.
for attempt in 1 2 3; do
  log="gradle-instrumented-attempt-${attempt}.log"
  echo "Instrumented test attempt ${attempt}/3"

  set +e
  ./gradlew --no-daemon --max-workers=2 --no-parallel connectedDebugAndroidTest --stacktrace 2>&1 | tee "$log"
  result=${PIPESTATUS[0]}
  set -e

  if [ "$result" -eq 0 ]; then
    echo "Instrumented tests passed."
    exit 0
  fi

  if ! grep -Eqi 'HTTP 429|status code 429|Too Many Requests|HTTP 50[234]|status code 50[234]' "$log"; then
    echo "Gradle failed for a non-transient reason; not retrying (exit $result)." >&2
    exit "$result"
  fi

  if [ "$attempt" -lt 3 ]; then
    delay=$((attempt * 20))
    echo "Transient repository throttling detected; retrying after ${delay}s."
    sleep "$delay"
  fi
done

echo "Gradle dependency repository remained unavailable after 3 attempts." >&2
exit 1
