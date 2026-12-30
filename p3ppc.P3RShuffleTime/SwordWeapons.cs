using Reloaded.Hooks.Definitions.X64;

namespace p3ppc.P3RShuffleTime;
public unsafe partial class Mod
{
    private const int WeaponBlockSize = 0x100, WeaponEntrySize = 8, WeaponEntries = 32;
    private const int MaleProtag = 1, MemberJoinedFlag = 0x14F, MitsuruFlag = 0x140, ShinjiroFlag = 0xA8;

    private readonly int[] _slotWeapon = new int[8];
    private nint _makotoWeapons, _kotoneWeapons;
    private IsFemcDelegate? _isFemc;
    private CanMemberEquipItemDelegate? _canMemberEquip;

    // With Skill Cards off a Sword card still gives a weapon, rolled here when the cards are dealt so it can be previewed
    private void SetupSwordWeapons()
    {
        Utils.SigScan("48 8D 0D ?? ?? ?? ?? 49 C1 E6 08 4C 8D 05 ?? ?? ?? ?? 85 C0", "Shuffle Weapon Tables", address =>
        {
            _makotoWeapons = (nint)Utils.GetGlobalAddress(address + 3);
            _kotoneWeapons = (nint)Utils.GetGlobalAddress(address + 14);
        });

        Utils.SigScan("48 83 EC 28 48 8D 0D ?? ?? ?? ?? E8 ?? ?? ?? ?? 0F B6 05 ?? ?? ?? ?? C1 E8 07", "IsFemc", address =>
        {
            _isFemc = _hooks.CreateWrapper<IsFemcDelegate>(address, out _);
        });

        Utils.SigScan("48 89 5C 24 ?? 57 48 83 EC 20 0F B7 F9 0F B7 DA 48 8D 0D ?? ?? ?? ?? E8 ?? ?? ?? ?? F6 05 ?? ?? ?? ?? 80", "CanMemberEquipItem", address =>
        {
            _canMemberEquip = _hooks.CreateWrapper<CanMemberEquipItemDelegate>(address, out _);
        });
    }

    // Same roll as the game: entries someone in the party can equip, weighted by the table
    private int RollWeapon(int rank)
    {
        if (_makotoWeapons == 0 || _isFemc == null || _canMemberEquip == null || _bitCheck == null)
        {
            return 0;
        }

        nint block = (_isFemc() != 0 ? _kotoneWeapons : _makotoWeapons) + rank * WeaponBlockSize;
        List<(int Item, int Weight)> candidates = new();
        for (int i = 0; i < WeaponEntries; i++)
        {
            short item = *(short*)(block + i * WeaponEntrySize);
            if (item == -1)
            {
                break;
            }

            if (Equippable(item))
            {
                candidates.Add((item, *(short*)(block + i * WeaponEntrySize + 6)));
            }
        }

        int total = candidates.Sum(c => Math.Max(0, c.Weight));
        if (total <= 0)
        {
            return 0;
        }

        int roll = Random.Shared.Next(total);
        foreach (var (item, weight) in candidates)
        {
            roll -= Math.Max(0, weight);
            if (roll < 0)
            {
                return item;
            }
        }
        return 0;
    }

    private bool Equippable(short item)
    {
        if (_canMemberEquip!(item, MaleProtag) != 0)
        {
            return true;
        }

        for (int member = 1; member < 10; member++)
        {
            if (_bitCheck!(MemberJoinedFlag + member) == 0 || _canMemberEquip(item, (short)(member + MaleProtag)) == 0)
            {
                continue;
            }
            if (member == 3 && _bitCheck(MitsuruFlag) == 0 || member == 8 && _bitCheck(ShinjiroFlag) == 0)
            {
                continue;
            }
            return true;
        }
        return false;
    }

    private int GetPickedWeapon(int rank) =>
        TryGetPickedSlot(0, rank, out int slot) ? _slotWeapon[slot] : 0;

    // Preview text and the item description box take the PC item index, only Skill Cards are offset
    private static int PreviewItemIndex(int itemId) => IsSkillCard(itemId) ? ToPcItemIndex(itemId) : itemId;

    [Function(CallingConventions.Microsoft)]
    private delegate byte IsFemcDelegate();

    [Function(CallingConventions.Microsoft)]
    private delegate byte CanMemberEquipItemDelegate(short item, short member);
}
