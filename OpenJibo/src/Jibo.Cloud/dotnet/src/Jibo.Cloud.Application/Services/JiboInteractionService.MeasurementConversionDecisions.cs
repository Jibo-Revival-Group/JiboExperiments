namespace Jibo.Cloud.Application.Services;

public sealed partial class JiboInteractionService
{
    private JiboInteractionDecision BuildMeasurementConversionDecision(string transcript)
    {
        if (!HowManyUnitsCommandParser.TryParse(transcript, out var query))
            return new JiboInteractionDecision(
                "measurement_conversion",
                MeasurementConversionSpokenReplyFormatter.FormatUnresolved());

        return BuildMeasurementConversionDecision(query);
    }

    private JiboInteractionDecision BuildMeasurementConversionDecision(HowManyUnitsQuery query)
    {
        if (measurementConversionCatalog is null ||
            !measurementConversionCatalog.TryResolve(query.SmallUnitPhrase, query.LargeUnitPhrase, out var entry))
            return new JiboInteractionDecision(
                "measurement_conversion",
                MeasurementConversionSpokenReplyFormatter.FormatUnresolved());

        return new JiboInteractionDecision(
            "measurement_conversion",
            MeasurementConversionSpokenReplyFormatter.Format(entry));
    }
}
