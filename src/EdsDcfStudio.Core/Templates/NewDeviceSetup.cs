using System.Globalization;
using EdsDcfNet.Models;
using EdsDcfNet.PdoTesting;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Mapping;

namespace EdsDcfStudio.Core.Templates;

/// <summary>
/// Writes the technical part of <see cref="NewDeviceOptions"/> into a device made from a template:
/// each statement to every place of the file that repeats it.
/// </summary>
internal static class NewDeviceSetup
{
    private const ushort IdentityIndex = 0x1018;

    public static void Apply(DeviceDocument document, NewDeviceOptions options)
    {
        DeviceInfo info = document.DeviceInfo;

        info.VendorNumber = options.VendorNumber;
        info.ProductNumber = options.ProductNumber;
        info.RevisionNumber = options.RevisionNumber;

        // An existing device that is the starting point may lack the object; validation says so.
        if (document.ObjectDictionary.Objects.TryGetValue(IdentityIndex, out CanOpenObject? identity))
        {
            SetIdentity(identity, 1, options.VendorNumber);
            SetIdentity(identity, 2, options.ProductNumber);
            SetIdentity(identity, 3, options.RevisionNumber);
        }

        if (options.BitRates is { } bitRates)
        {
            SetBitRates(info.SupportedBaudRates, bitRates);
        }

        int rxPdos = Math.Max(options.RxPdos ?? 0, info.NrOfRxPdo);
        int txPdos = Math.Max(options.TxPdos ?? 0, info.NrOfTxPdo);
        if (rxPdos == info.NrOfRxPdo && txPdos == info.NrOfTxPdo)
        {
            return;
        }

        PdoParameters.Raise(document, PdoDirection.Receive, info.NrOfRxPdo, rxPdos);
        PdoParameters.Raise(document, PdoDirection.Transmit, info.NrOfTxPdo, txPdos);
        info.NrOfRxPdo = (ushort)rxPdos;
        info.NrOfTxPdo = (ushort)txPdos;

        document.ObjectDictionary.OptionalObjects.Sort();
    }

    private static void SetIdentity(CanOpenObject identity, byte subIndex, uint value)
    {
        if (identity.SubObjects.TryGetValue(subIndex, out CanOpenSubObject? entry))
        {
            entry.DefaultValue = string.Create(CultureInfo.InvariantCulture, $"0x{value:X8}");
        }
    }

    private static void SetBitRates(BaudRates rates, IReadOnlyCollection<ushort> supported)
    {
        rates.BaudRate10 = supported.Contains((ushort)10);
        rates.BaudRate20 = supported.Contains((ushort)20);
        rates.BaudRate50 = supported.Contains((ushort)50);
        rates.BaudRate125 = supported.Contains((ushort)125);
        rates.BaudRate250 = supported.Contains((ushort)250);
        rates.BaudRate500 = supported.Contains((ushort)500);
        rates.BaudRate800 = supported.Contains((ushort)800);
        rates.BaudRate1000 = supported.Contains((ushort)1000);
    }
}
