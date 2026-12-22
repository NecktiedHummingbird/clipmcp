#!/usr/bin/env bash
# Re-runs a workflow run whose jobs failed only because no hosted runner picked them up
# ("The job was not acquired by Runner ... even after multiple attempts"; macOS arm64 runners
# are often short). GitHub gives up on a queued job after about 15 minutes; with up to
# MAX_ATTEMPTS attempts in total a job may wait about MAX_ATTEMPTS x 15 minutes.
# Real failures are left alone: if any failed job did run, nothing is re-run.
#
# Usage: retry-runner-shortage.sh <owner/repo> <run id>   (needs GH_TOKEN; MAX_ATTEMPTS default 4)
set -euo pipefail

repo=$1
run=$2
max_attempts=${MAX_ATTEMPTS:-4}
shortage='was not acquired by Runner'

# Prints "yes" if the attempt failed only for lack of a runner, "no" otherwise.
only_runner_shortage() {
  local attempt=$1 job found=no
  for job in $(gh api "repos/$repo/actions/runs/$run/attempts/$attempt/jobs" --paginate \
      -q '.jobs[] | select(.conclusion == "failure" or .conclusion == "cancelled") | .id'); do
    if gh api "repos/$repo/check-runs/$job/annotations" -q '.[].message' | grep -q "$shortage"; then
      found=yes
    else
      echo no
      return
    fi
  done
  echo "$found"
}

while true; do
  read -r status conclusion attempt < <(gh api "repos/$repo/actions/runs/$run" \
    -q '[.status, (.conclusion // "none"), .run_attempt] | @tsv')
  if [[ $status != completed ]]; then
    echo "Run $run is $status (attempt $attempt); another retry is under way."
    exit 0
  fi
  if [[ $conclusion != failure && $conclusion != cancelled ]]; then
    echo "Run $run ended with $conclusion (attempt $attempt); nothing to do."
    exit 0
  fi
  if [[ $(only_runner_shortage "$attempt") != yes ]]; then
    echo "Run $run attempt $attempt failed for other reasons than a runner shortage; not re-running."
    exit 0
  fi
  if (( attempt >= max_attempts )); then
    echo "Run $run still had no runner after $attempt attempts; giving up."
    exit 1
  fi

  echo "Attempt $attempt of run $run found no runner; re-running its failed jobs."
  gh run rerun "$run" --repo "$repo" --failed
  # Wait for the new attempt to start, then until it is done.
  until [[ $(gh api "repos/$repo/actions/runs/$run" -q '.run_attempt') -gt $attempt ]]; do sleep 10; done
  gh run watch "$run" --repo "$repo" --interval 30 > /dev/null || true
done
