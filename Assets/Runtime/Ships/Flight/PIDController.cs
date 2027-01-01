public class PIDController
{
    private float _kP;
    private float _kI;
    private float _kD;

    private float _integral;
    private float _previousError;

    public PIDController(float p, float i, float d)
    {
        _kP = p;
        _kI = i;
        _kD = d;
    }

    public float GetOutput(float error, float deltaTime)
    {
        if (deltaTime <= 0f)
        {
            return 0f;
        }

        _integral += error * deltaTime;

        float derivative = (error - _previousError) / deltaTime;

        _previousError = error;

        return (_kP * error) + (_kI * _integral) + (_kD * derivative);
    }

    public float GetOutput(float error, float measuredRate, float deltaTime)
    {
        if (deltaTime <= 0f)
        {
            return 0f;
        }

        _integral += error * deltaTime;

        return (_kP * error) + (_kI * _integral) - (_kD * measuredRate);
    }

    public void Reset()
    {
        _integral = 0;
        _previousError = 0;
    }
}