import pytest

from find_photos import addresses, usable


@pytest.mark.parametrize("licence", ["CC BY-SA 4.0", "CC BY 2.0", "CC0", "CC0 1.0", "Public domain", "CC PDM 1.0", "CC BY-SA 3.0 us"])
def test_open_licences(licence):
    assert usable(licence)


@pytest.mark.parametrize("licence", ["CC BY-NC 2.0", "CC BY-ND 4.0", "CC BY-NC-SA 4.0", "All rights reserved", "", "Fair use"])
def test_other_licences_are_refused(licence):
    assert not usable(licence)


def test_addresses():
    assert addresses("483-485 Broadway (aka 56-58 Mercer Street)") == ["483-485 Broadway", "483 Broadway", "485 Broadway"]
    assert addresses("481 Broadway") == ["481 Broadway"]
    assert addresses("") == []
