#!/bin/sh
# Stops credentials from getting into git (this repository is public).
#
#   tools/check-secrets.sh              check the staged files
#   tools/check-secrets.sh <commit>     check all files of a commit or branch
#   tools/check-secrets.sh --install    install as pre-commit and pre-push hook of this clone
#
# Prints file, line and field name, never a value. Exit 1 = something found.
# What to do then: docs/local-secrets.md

FIELDS='^[[:space:]]*(accessToken|witClientAccessToken|_clientAccessToken|_?serverToken):[[:space:]]*[^[:space:]]'

search() {        # git grep: 0 = found, 1 = nothing found, more = error, which must not pass as clean
  git grep "$@"
  [ $? -le 1 ] || { echo "check-secrets: git grep failed" >&2; echo "check-secrets could not run"; }
}

check_files() {   # $1 = commit, empty for the index
  if [ -n "$1" ]; then cached= ; else cached=--cached; fi
  hits=$(
    search -InE $cached "$FIELDS" $1 -- '*.asset' '*.prefab' '*.unity' | sed -E 's/(Token):.*/\1 is not empty/'
    search -IlE $cached '"serverToken"[[:space:]]*:[[:space:]]*"[^"]' $1 -- '*wit.config' | sed 's/$/: contains a Wit.ai server token/'
  )
  [ -z "$hits" ] && return 0
  echo "check-secrets: credentials found:" >&2
  echo "$hits" | sed 's/^/  /' >&2
  echo "Empty the field or untrack the file, see docs/local-secrets.md" >&2
  return 1
}

check_push() {    # reads git's pre-push lines: local ref, local sha, remote ref, remote sha
  bad=0
  while read -r _ sha _ _; do
    case "$sha" in ''|*[!0]*) ;; *) continue ;; esac   # all zeros = branch deletion
    [ -z "$sha" ] && continue
    check_files "$sha" || bad=1
    if command -v gitleaks >/dev/null 2>&1; then
      gitleaks git . --log-opts="$sha --not --remotes" --redact=100 --no-banner --log-level=error >&2 \
        || { echo "check-secrets: gitleaks found something in the new commits" >&2
             echo "  details: gitleaks git . --log-opts='$sha --not --remotes' --redact=100 -v" >&2; bad=1; }
    fi
  done
  return $bad
}

install_hooks() {
  dir=$(git rev-parse --git-path hooks) && mkdir -p "$dir" || return 1
  tr -d '\r' < "$0" > "$dir/check-secrets.sh"
  for hook in pre-commit pre-push; do
    file="$dir/$hook"
    if [ -f "$file" ] && grep -q check-secrets "$file"; then echo "$hook: already installed"; continue; fi
    {
      echo '#!/bin/sh'
      if [ "$hook" = pre-push ]; then
        # The next hook in the file (Git LFS) reads the same stdin, so hand it on.
        echo 'refs=$(cat)'
        echo 'printf "%s\n" "$refs" | sh "$(dirname "$0")/check-secrets.sh" --pre-push || exit 1'
        echo 'exec <<REFS'
        echo '$refs'
        echo 'REFS'
      else
        echo 'sh "$(dirname "$0")/check-secrets.sh" || exit 1'
      fi
      if [ -f "$file" ]; then sed '1{/^#!/d;}' "$file"; fi
    } > "$file.new" && mv "$file.new" "$file" && chmod +x "$file" && echo "$hook: installed"
  done
}

case "${1:-}" in
  --install)  install_hooks ;;
  --pre-push) check_push ;;
  '')         check_files '' ;;
  *)          git rev-parse --verify --quiet "$1^{commit}" >/dev/null || { echo "check-secrets: no such commit: $1" >&2; exit 2; }
              check_files "$1" ;;
esac
