namespace YhLibrary.Mdb;

public enum MdbPeripheralAddress : byte
{
    CoinChanger = 0x08,
    Cashless1 = 0x10,
    CommunicationsGateway = 0x18,
    Display = 0x20,
    EnergyManagement = 0x40,
    BillValidator = 0x30,
    Cashless2 = 0x60,
    UsdcValidator = 0x70,
}
