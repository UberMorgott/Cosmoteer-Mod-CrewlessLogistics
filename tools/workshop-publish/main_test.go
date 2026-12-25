//go:build windows

package main

import (
	"os"
	"path/filepath"
	"strings"
	"testing"
	"unsafe"
)

func TestVisibilityFor(t *testing.T) {
	for _, c := range []struct {
		flag   string
		create bool
		want   int
	}{
		{"", false, -1}, // update without -visibility: leave unchanged
		{"", true, 2},   // create without -visibility: private
		{"public", false, 0},
		{"hidden", true, 3},
		{"unlisted", false, 3},
	} {
		if got, err := visibilityFor(c.flag, c.create); err != nil || got != c.want {
			t.Errorf("visibilityFor(%q, %v) = %d, %v; want %d", c.flag, c.create, got, err, c.want)
		}
	}
	if _, err := visibilityFor("bogus", false); err == nil {
		t.Error("bogus visibility accepted")
	}
}

// GetAPICallResult / GetQueryUGCResult require exact native struct sizes and offsets.
func TestCallbackStructSizes(t *testing.T) {
	if s := unsafe.Sizeof(steamUGCQueryCompleted{}); s != 280 {
		t.Errorf("SteamUGCQueryCompleted_t size %d, want 280", s)
	}
	if s := unsafe.Sizeof(steamUGCDetails{}); s != 9784 {
		t.Errorf("SteamUGCDetails_t size %d, want 9784", s)
	}
	if o := unsafe.Offsetof(steamUGCDetails{}.FileID); o != 0 {
		t.Errorf("SteamUGCDetails_t.FileID offset %d, want 0", o)
	}
	if o := unsafe.Offsetof(steamUGCDetails{}.Result); o != 8 {
		t.Errorf("SteamUGCDetails_t.Result offset %d, want 8", o)
	}
}

func TestStageContentSkipsRuntimeJunk(t *testing.T) {
	src, dst := t.TempDir(), t.TempDir()
	keep := []string{"Mod.dll", "mod.rules", "assets/a.png", "README.md"}
	junk := []string{".workshop", "Mod.log", "SharedShip.LOG", "Autofleet.state.json", "Autofleet.saves/x.json", "Autofleet.profiles.json.bad", "MiningDrone.settings.json"}
	for _, f := range append(keep, junk...) {
		p := filepath.Join(src, f)
		if err := os.MkdirAll(filepath.Dir(p), 0o755); err != nil {
			t.Fatal(err)
		}
		if err := os.WriteFile(p, []byte("x"), 0o644); err != nil {
			t.Fatal(err)
		}
	}
	n, _, err := stageContent(src, dst)
	if err != nil {
		t.Fatal(err)
	}
	if n != len(keep) {
		t.Errorf("staged %d files, want %d", n, len(keep))
	}
	for _, f := range keep {
		if _, err := os.Stat(filepath.Join(dst, f)); err != nil {
			t.Errorf("missing %s", f)
		}
	}
	for _, f := range junk {
		if _, err := os.Stat(filepath.Join(dst, f)); err == nil {
			t.Errorf("junk staged: %s", f)
		}
	}
}

func TestDependencyResultIdempotent(t *testing.T) {
	for r, ok := range map[int32]bool{kEResultOK: true, kEResultDuplicateRequest: true, 2: false, 9: false} {
		if got := dependencyResultErr(r) == nil; got != ok {
			t.Errorf("EResult %d: success %v, want %v", r, got, ok)
		}
	}
}

func TestCheckGameVersionPins(t *testing.T) {
	if err := checkGameVersionPins(3827751334, nil); err != nil {
		t.Errorf("nil ranges rejected: %v", err)
	}
	if err := checkGameVersionPins(3827751334, []gameVersionRange{{}, {}}); err != nil {
		t.Errorf("empty ranges rejected: %v", err)
	}
	err := checkGameVersionPins(3827751334, []gameVersionRange{
		{},
		{min: "0.30.4", max: "0.30.4"},
		{min: "0.30.5"},
		{max: "0.30.6"},
	})
	if err == nil {
		t.Fatal("expected error for pinned ranges")
	}
	msg := err.Error()
	for _, want := range []string{
		"3 linked game-version pin(s)",
		"0.30.4..0.30.4",
		"0.30.5..*",
		"*..0.30.6",
		"https://steamcommunity.com/sharedfiles/filedetails/changelog/3827751334",
		"Clear",
	} {
		if !strings.Contains(msg, want) {
			t.Errorf("error %q missing %q", msg, want)
		}
	}
}
