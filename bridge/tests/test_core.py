import pytest

from gtrun_bridge.config import Config, parse
from gtrun_bridge.core import Sample, PaceLatch, SpeedTracker, stick_for

TABLE = Config().pad.stick


def run(tracker, start, seconds, kph=None, mode=2):
    """Tick at 20 Hz, feeding a sample every 0.4 s unless kph is None. Returns the last speed."""
    speed = 0.0
    for i in range(int(seconds * 20)):
        now = start + i * 0.05
        if kph is not None and i % 8 == 0:
            tracker.update(Sample(now, kph, mode))
        speed = tracker.speed(now)
    return speed


def test_no_reading_means_no_speed():
    tracker = SpeedTracker(1, 2)
    assert tracker.is_stale(0) and tracker.speed(0) == 0


def test_speed_is_smoothed_towards_target():
    tracker = SpeedTracker(1, 2)
    assert run(tracker, 0, 1.05, 3.6) == pytest.approx(0.632, abs=0.02)
    assert run(tracker, 1.05, 6, 3.6) == pytest.approx(1.0, abs=0.01)


@pytest.mark.parametrize(("kph", "mode"), [(0, 3), (3.2, 3), (3.2, 1), (3.2, 8), (0, 2)])
def test_belt_stop_is_immediate_and_resets_the_average(kph, mode):
    tracker = SpeedTracker(1, 2)
    run(tracker, 0, 5, 7.2)
    tracker.update(Sample(5, kph, mode))
    assert tracker.speed(5) == 0
    tracker.update(Sample(5.1, 7.2, 2))
    assert tracker.speed(5.1) < 0.5


def test_warmup_and_slowest_belt_speed_count_as_moving():
    assert run(SpeedTracker(1, 2), 0, 5, 0.8, mode=10) == pytest.approx(0.22, abs=0.01)


def test_goes_idle_when_readings_stop():
    tracker = SpeedTracker(1, 2)
    run(tracker, 0, 5, 7.2)
    last = tracker.sample.t
    assert tracker.speed(last + 1.95) > 0
    assert tracker.speed(last + 2.05) == 0 and tracker.is_stale(last + 2.05)


def test_stick_table():
    assert stick_for(0, TABLE) == 0
    assert stick_for(0.01, TABLE) == 0.35
    assert stick_for(1.005, TABLE) == pytest.approx(0.45)
    assert stick_for(99, TABLE) == 1.0
    pushes = [stick_for(i / 100, TABLE) for i in range(500)]
    assert pushes == sorted(pushes)


def test_sprint_does_not_flicker():
    sprint = PaceLatch(8.0)  # on at 3.554 m/s, off below 3.544
    assert [sprint.update(s) for s in (3.55, 3.56, 3.55, 3.54, 3.55, 0)] == [
        False, True, True, False, False, False
    ]  # fmt: skip


@pytest.mark.parametrize(
    "data",
    [
        {"activation_code": "x"},
        {"pad": {"nope": 1}},
        {"keys": {"jog_mph": 9}},
        {"panic_key": "w"},
        {"stale_s": 0},
        {"port": 0},
        {"port": 99999},
        {"pad": {"stick": [[1, 0.5], [1, 0.6]]}},
        {"pad": {"stick": [[1, 1.5]]}},
    ],
)
def test_bad_config_is_rejected(data):
    with pytest.raises(ValueError):
        parse(data)
